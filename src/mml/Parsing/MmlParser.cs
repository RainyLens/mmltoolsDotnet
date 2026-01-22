namespace mml;

public static class MmlParser
{
	public static MmlSong Parse(string input)
	{
		ArgumentNullException.ThrowIfNull(input);
		return Parse(input.AsSpan());
	}

	public static MmlSong Parse(ReadOnlySpan<char> input)
		=> new Parser(input).ParseSong();

	private ref struct Parser
	{
		private const uint DefaultLoopRepeatCount = 2;
		private const uint MaxLoopRepeatCount = 1024;

		// NOTE-NUMBER COMPAT (2025-12-17):
		// Some MML environments interpret Nxx differently from raw MIDI note numbers.
		// User requested: N60 should equal C5 (i.e. the same as O5 C, which is MIDI 72
		// under the existing note-letter mapping where O4 C == MIDI 60).
		// Therefore we apply a fixed offset: midi = N + 12.
		private const int NoteNumberOffset = 12;

		// MULTI-TRACK COMPAT (2025-12-17):
		// For comma-separated tracks ("A, B, C"), tracks should be parsed independently,
		// but the *first* track's *first* T and V are implicitly applied to subsequent tracks.
		// Later T/V changes in track 0 must NOT affect other tracks.
		private int _trackIndex;
		private bool _haveImplicitTempo;
		private float _implicitTempo;
		private bool _haveImplicitVolume;
		private byte _implicitVolume;

		private readonly List<List<MmlEvent>> _tracks;
		private List<MmlEvent> _current;
		private MmlParserState _state;
		private SpanReader _reader;

		private bool _tiePending;
		private byte _tiePitch;
		private int _tieEventIndex = -1;

		internal Parser(ReadOnlySpan<char> input)
		{
			_tracks = new List<List<MmlEvent>>();
			_current = new List<MmlEvent>();
			_state = MmlParserState.Default;
			_reader = new SpanReader(input);

			_tiePending = false;
			_tiePitch = 0;
			_tieEventIndex = -1;

			_trackIndex = 0;
			_haveImplicitTempo = false;
			_implicitTempo = MmlParserState.Default.Tempo;
			_haveImplicitVolume = false;
			_implicitVolume = MmlParserState.Default.Volume;
		}

		internal MmlSong ParseSong()
		{
			ParseStream(allowTrackSeparator: true, allowTerminator: true);
			CancelPendingTie();
			_tracks.Add(_current);
			return new MmlSong { Tracks = _tracks.ConvertAll(e => new MmlTrack { Events = e }) };
		}

		private void ParseStream(bool allowTrackSeparator, bool allowTerminator)
		{
			while (_reader.TryReadNonWhitespace(out char c))
			{
				if (allowTrackSeparator && c is ',')
				{
					HandleTrackSeparator();
					continue;
				}

				if (allowTerminator && c is ';')
				{
					CancelPendingTie();
					return;
				}

				if (c is '[')
				{
					ParseLoop();
					continue;
				}

				if (c is '>') { _state = _state with { Octave = ClampOctave(_state.Octave + 1) }; continue; }
				if (c is '<') { _state = _state with { Octave = ClampOctave(_state.Octave - 1) }; continue; }

				char up = char.ToUpperInvariant(c);
				switch (up)
				{
					case 'T':
						ParseTempo();
						break;
					case 'O':
						ParseOctave();
						break;
					case 'L':
						ParseDefaultLength();
						break;
					case 'V':
						ParseVolume();
						break;
					case 'R':
						ParseRest();
						break;
					case 'N':
						ParseNoteNumber();
						break;
					default:
						if (IsNoteLetter(up))
						{
							ParseNoteLetter(up);
						}
						// 알 수 없는 문자는 조용히 무시
						break;
				}
			}
		}

		private void HandleTrackSeparator()
		{
			CancelPendingTie();
			_tracks.Add(_current);
			_current = new List<MmlEvent>();
			_trackIndex++;

			// ',' starts a new track/channel.
			// Important: treat each track as an independent MML stream.
			// This makes parsing "A, B, C" equivalent to parsing A/B/C separately.
			_state = MmlParserState.Default;
			_tiePending = false;
			_tiePitch = 0;
			_tieEventIndex = -1;
			EmitImplicitInitialTempoVolumeForTrack();
		}

		private void ParseLoop()
		{
			// Parse a bracket loop: [ ... ]n
			// Implement by re-parsing the loop body for each repeat so that
			// stateful commands like '>'/'<' (octave shifts) accumulate properly.
			if (!_reader.TryReadBracketedSection(out ReadOnlySpan<char> body))
			{
				ThrowHelper.ThrowInvalidDataException("루프 '[]'가 닫히지 않았습니다");
			}

			uint repeat = DefaultLoopRepeatCount;
			if (_reader.TryReadUInt32SkippingWhitespace(out uint n))
			{
				repeat = n;
			}

			if (repeat == 0) return;
			if (repeat > MaxLoopRepeatCount)
			{
				ThrowHelper.ThrowInvalidDataException($"루프 반복 횟수가 너무 큽니다: {repeat} (max {MaxLoopRepeatCount})");
			}

			SpanReader saved = _reader;
			for (uint i = 0; i < repeat; i++)
			{
				_reader = new SpanReader(body);
				ParseStream(allowTrackSeparator: false, allowTerminator: false);
			}
			_reader = saved;
		}

		private void ParseTempo()
		{
			if (!_reader.TryReadUInt32SkippingWhitespace(out uint tempo))
			{
				ThrowHelper.ThrowInvalidDataException("T 뒤에 숫자가 필요합니다");
			}
			_state = _state with { Tempo = tempo };
			_current.Add(new MmlSetTempoEvent(_state.Tempo));

			if (_trackIndex == 0 && !_haveImplicitTempo)
			{
				_haveImplicitTempo = true;
				_implicitTempo = _state.Tempo;
			}
		}

		private void ParseOctave()
		{
			if (!_reader.TryReadUInt32SkippingWhitespace(out uint octave))
			{
				ThrowHelper.ThrowInvalidDataException("O 뒤에 숫자가 필요합니다");
			}
			_state = _state with { Octave = ClampOctave(unchecked((int)octave)) };
		}

		private static int ClampOctave(int octave)
		{
			// MIDI note range is 0..127. Under this parser's mapping (O4 C == 60),
			// octaves outside a reasonable range are never representable anyway.
			// Clamp to avoid negative octave via repeated '<' in some MML/3MLE inputs.
			return Math.Clamp(octave, 0, 9);
		}

		private void ParseDefaultLength()
		{
			if (!_reader.TryReadUInt32SkippingWhitespace(out uint len) || len == 0)
			{
				ThrowHelper.ThrowInvalidDataException("L 뒤에 0이 아닌 숫자가 필요합니다");
			}

			// DEFAULT LENGTH DOTS (2025-12-17):
			// Support dotted default lengths like "L1.".
			// Some MML environments interpret L1. as a dotted whole note default length
			// (4 beats * 1.5 = 6 beats). If we ignore the dot, every subsequent lengthless
			// note/rest becomes shorter by 2 beats each, which can accumulate into large
			// timing drift (e.g., 20 rests => 40 beats => 10 measures in 4/4).
			float lengthBeats = 4.0f / len;
			int dotCount = 0;
			while (_reader.TryConsumeSkippingWhitespace('.')) dotCount++;
			if (dotCount > 0)
			{
				lengthBeats *= DottedLengthFactor(dotCount);
			}

			_state = _state with { DefaultLengthBeats = lengthBeats };
		}

		private void ParseVolume()
		{
			byte vol = _state.Volume;
			if (_reader.TryReadUInt32SkippingWhitespace(out uint v))
			{
				vol = (byte)Math.Clamp((int)v, 0, 15);
				_state = _state with { Volume = vol };
			}
			_current.Add(new MmlSetVolumeEvent(vol));

			if (_trackIndex == 0 && !_haveImplicitVolume)
			{
				_haveImplicitVolume = true;
				_implicitVolume = vol;
			}
		}

		private void EmitImplicitInitialTempoVolumeForTrack()
		{
			// Only for tracks after the first.
			if (_trackIndex <= 0) return;

			// Apply track0's first T/V implicitly at the start of this track.
			// Emit as explicit events so downstream conversion (time mapping) is deterministic.
			if (_haveImplicitTempo && _implicitTempo != MmlParserState.Default.Tempo)
			{
				_state = _state with { Tempo = _implicitTempo };
				_current.Add(new MmlSetTempoEvent(_implicitTempo));
			}
			if (_haveImplicitVolume && _implicitVolume != MmlParserState.Default.Volume)
			{
				_state = _state with { Volume = _implicitVolume };
				_current.Add(new MmlSetVolumeEvent(_implicitVolume));
			}
		}

		private void ParseRest()
		{
			CancelPendingTie();
			float lengthBeats = ReadOptionalLengthAndDots(_state.DefaultLengthBeats);
			_current.Add(new MmlRestEvent(lengthBeats));
		}

		private void ParseNoteNumber()
		{
			if (!_reader.TryReadUInt32SkippingWhitespace(out uint noteNumber))
			{
				ThrowHelper.ThrowInvalidDataException("N 뒤에 숫자가 필요합니다");
			}

			int pitchI32 = unchecked((int)noteNumber) + NoteNumberOffset;
			if ((uint)pitchI32 > 127u)
			{
				ThrowHelper.ThrowInvalidDataException($"노트 번호가 범위를 벗어났습니다: N{noteNumber} (offset {NoteNumberOffset} => {pitchI32})");
			}

			byte pitch = (byte)pitchI32;
			bool tieFromPrevious = ConsumePendingTieOrCancel(pitch);
			float lengthBeats = ReadOptionalLengthAndDots(_state.DefaultLengthBeats);

			int thisIndex = _current.Count;
			_current.Add(new MmlNoteNumberEvent(pitch, lengthBeats, TieFromPrevious: tieFromPrevious));
			if (_reader.TryConsumeSkippingWhitespace('&'))
			{
				_tiePending = true;
				_tiePitch = pitch;
				_tieEventIndex = thisIndex;
				SetTieToNext(thisIndex);
			}
		}

		private void ParseNoteLetter(char upperNote)
		{
			byte pitch = ComputeNotePitch(upperNote, _state.Octave);
			bool tieFromPrevious = ConsumePendingTieOrCancel(pitch);
			float lengthBeats = ReadOptionalLengthAndDots(_state.DefaultLengthBeats);

			int thisIndex = _current.Count;
			_current.Add(new MmlNoteEvent(pitch, lengthBeats, TieFromPrevious: tieFromPrevious));
			if (_reader.TryConsumeSkippingWhitespace('&'))
			{
				_tiePending = true;
				_tiePitch = pitch;
				_tieEventIndex = thisIndex;
				SetTieToNext(thisIndex);
			}
		}

		private float ReadOptionalLengthAndDots(float defaultLengthBeats)
		{
			_reader.SkipWhitespace();

			float lengthBeats = defaultLengthBeats;
			if (_reader.TryReadUInt32(out uint denom) && denom != 0)
			{
				lengthBeats = 4.0f / denom;
			}

			int dotCount = 0;
			while (_reader.TryConsumeSkippingWhitespace('.')) dotCount++;

			if (dotCount > 0)
			{
				lengthBeats *= DottedLengthFactor(dotCount);
			}

			return lengthBeats;
		}

		private byte ComputeNotePitch(char upperNote, int octave)
		{
			int pitchClass = GetPitchClass(upperNote);

			// optional accidental after whitespace
			_reader.SkipWhitespace();
			if (_reader.TryConsume('+') || _reader.TryConsume('#')) pitchClass += 1;
			else if (_reader.TryConsume('-')) pitchClass -= 1;

			int pitch = pitchClass + ((octave + 1) * 12);
			if ((uint)pitch > 127u) ThrowHelper.ThrowInvalidDataException($"노트 번호가 범위를 벗어났습니다: {pitch}");
			return (byte)pitch;
		}

		private static bool IsNoteLetter(char upper)
			=> upper is 'C' or 'D' or 'E' or 'F' or 'G' or 'A' or 'B';

		private static int GetPitchClass(char upperNote)
			=> upperNote switch
			{
				'C' => 0,
				'D' => 2,
				'E' => 4,
				'F' => 5,
				'G' => 7,
				'A' => 9,
				'B' => 11,
				_ => throw new InvalidOperationException("Unreachable"),
			};

		private static float DottedLengthFactor(int dotCount)
		{
			// base * (1 + 1/2 + 1/4 + ... ) = base * (2 - 1/2^n)
			float pow = 1.0f;
			for (int i = 0; i < dotCount; i++) pow *= 0.5f;
			return 2.0f - pow;
		}

		private void SetTieToNext(int index)
		{
			switch (_current[index])
			{
				case MmlNoteEvent n:
					_current[index] = n with { TieToNext = true };
					break;
				case MmlNoteNumberEvent nn:
					_current[index] = nn with { TieToNext = true };
					break;
			}
		}

		private void ClearTieToNext(int index)
		{
			switch (_current[index])
			{
				case MmlNoteEvent n:
					_current[index] = n with { TieToNext = false };
					break;
				case MmlNoteNumberEvent nn:
					_current[index] = nn with { TieToNext = false };
					break;
			}
		}

		private void CancelPendingTie()
		{
			if (!_tiePending) { _tieEventIndex = -1; return; }
			if ((uint)_tieEventIndex < (uint)_current.Count) ClearTieToNext(_tieEventIndex);
			_tiePending = false;
			_tieEventIndex = -1;
		}

		private bool ConsumePendingTieOrCancel(byte pitch)
		{
			if (!_tiePending) return false;
			if (_tiePitch == pitch)
			{
				_tiePending = false;
				_tieEventIndex = -1;
				return true;
			}

			CancelPendingTie();
			return false;
		}
	}

	private ref struct SpanReader
	{
		private readonly ReadOnlySpan<char> _input;
		public int Index;

		public SpanReader(ReadOnlySpan<char> input)
		{
			_input = input;
			Index = 0;
		}

		public readonly bool End => (uint)Index >= (uint)_input.Length;

		public bool TryReadNonWhitespace(out char c)
		{
			int i = Index;
			while ((uint)i < (uint)_input.Length && char.IsWhiteSpace(_input[i])) i++;
			if ((uint)i >= (uint)_input.Length)
			{
				c = default;
				return false;
			}
			Index = i + 1;
			c = _input[i];
			return true;
		}

		public readonly char Peek()
			=> _input[Index];

		public char Read()
			=> _input[Index++];

		public bool TryConsume(char expected)
		{
			if (!End && Peek() == expected)
			{
				Index++;
				return true;
			}
			return false;
		}

		public void SkipWhitespace()
		{
			while ((uint)Index < (uint)_input.Length && char.IsWhiteSpace(_input[Index]))	Index++;
		}

		public bool TryConsumeSkippingWhitespace(char expected)
		{
			int saved = Index;
			SkipWhitespace();
			if (TryConsume(expected)) return true;
			Index = saved;
			return false;
		}

		public bool TryReadUInt32SkippingWhitespace(out uint value)
		{
			SkipWhitespace();
			return TryReadUInt32(out value);
		}

		public bool TryReadUInt32(out uint value)
		{
			value = 0;
			int start = Index;
			while ((uint)Index < (uint)_input.Length)
			{
				uint digit = (uint)(_input[Index] - '0');
				if (digit > 9u) break;
				value = (value * 10u) + digit;
				Index++;
			}
			return Index != start;
		}

		public bool TryReadBracketedSection(out ReadOnlySpan<char> body)
		{
			// Assumes the opening '[' has already been consumed.
			int start = Index;
			int depth = 1;
			while ((uint)Index < (uint)_input.Length)
			{
				char c = _input[Index++];
				if (c == '[')
				{
					depth++;
					continue;
				}
				if (c == ']')
				{
					depth--;
					if (depth == 0)
					{
						int endExclusive = Index - 1;
						body = _input.Slice(start, endExclusive - start);
						return true;
					}
				}
			}

			body = default;
			return false;
		}
	}
}
