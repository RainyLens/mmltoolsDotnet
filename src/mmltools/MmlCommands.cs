using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using mml;

internal static class MmlCommands
{
	public static int Run(string[] args)
	{
		if (args.Length < 1)
		{
			PrintUsage();
			return 2;
		}

		string cmd = args[0].ToLowerInvariant();
		switch (cmd)
		{
			case "export-midi":
				return ExportMidi(args);
			case "compare-midi":
				return CompareMidi(args);
			default:
				PrintUsage();
				return 2;
		}
	}

	private static void PrintUsage()
	{
		Console.Error.WriteLine("Usage:");
		Console.Error.WriteLine("  mml-tools mml export-midi [--track-tempo] [--n-offset <int>] [input.mml] [out.mid] [--no-prompt]");
		Console.Error.WriteLine("  mml-tools mml compare-midi [--track-tempo] [--n-offset <int>] [input.mml] [reference.mid] [--no-prompt]");
		Console.Error.WriteLine();
		Console.Error.WriteLine("Notes:");
		Console.Error.WriteLine("  - input.mml can be a raw MML file or a 3MLE-style file with [ChannelN] sections.");
		Console.Error.WriteLine("  - if out.mid is omitted, it defaults to out/<input>.mid.");
		Console.Error.WriteLine("  - if input.mml is omitted, scans the executable directory and prompts you to pick.");
		Console.Error.WriteLine("  - compare-midi: if reference.mid is omitted, scans the executable directory for .mid.");
		Console.Error.WriteLine("  - --no-prompt: skip prompts and select the first match.");
		Console.Error.WriteLine("  - default: global tempo (3MLE-style).");
		Console.Error.WriteLine("  - --track-tempo: apply tempo changes per channel (legacy behavior).");
		Console.Error.WriteLine("  - --n-offset: adds an offset to Nxx notes only (e.g. -12 to make N60=C4 if your library uses N60=C5).");
	}

	private static int ExportMidi(string[] args)
	{
		if (!TryParseOptions(args, out var opt, out var noPrompt, out string? inPath, out string? outPath))
		{
			PrintUsage();
			return 2;
		}
		if (inPath is null)
		{
			inPath = CliPick.PickFileFromExeDir(new[] { "*.mml", "*.txt" }, "MML", noPrompt);
			if (inPath is null)
			{
				Console.Error.WriteLine("Input was omitted, and no .mml/.txt was found next to the executable.");
				return 2;
			}
		}
		inPath = CliPath.ResolveExistingFile(inPath);
		if (!File.Exists(inPath))
		{
			Console.Error.WriteLine("Input file not found.");
			return 2;
		}
		outPath ??= CliPath.DefaultOutPath(inPath, ".mid");
		string mmlText = MmlTextLoader.LoadAsCombinedMmlFromPath(inPath);
		MmlSong song = MmlParser.Parse(mmlText);

		var evs = MmlTimingConverter.ToMidiEvents(song, opt);
		byte[] midi = SimpleMidiWriter.WriteFromSecondsEvents(evs);
		File.WriteAllBytes(outPath, midi);
		Console.WriteLine($"Wrote: {outPath}");
		return 0;
	}

	private static int CompareMidi(string[] args)
	{
		if (!TryParseOptions(args, out var opt, out var noPrompt, out string? mmlPath, out string? midPath))
		{
			PrintUsage();
			return 2;
		}

		if (mmlPath is null)
		{
			mmlPath = CliPick.PickFileFromExeDir(new[] { "*.mml", "*.txt" }, "MML", noPrompt);
			if (mmlPath is null)
			{
				Console.Error.WriteLine("Input was omitted, and no .mml/.txt was found next to the executable.");
				return 2;
			}
		}
		if (midPath is null)
		{
			midPath = CliPick.PickFileFromExeDir(new[] { "*.mid" }, "MIDI", noPrompt);
			if (midPath is null)
			{
				Console.Error.WriteLine("Reference MIDI was omitted, and no .mid was found next to the executable.");
				return 2;
			}
		}

		mmlPath = CliPath.ResolveExistingFile(mmlPath);
		midPath = CliPath.ResolveExistingFile(midPath);
		if (!File.Exists(mmlPath))
		{
			Console.Error.WriteLine("Input file not found.");
			return 2;
		}
		if (!File.Exists(midPath))
		{
			Console.Error.WriteLine("Reference MIDI not found.");
			return 2;
		}
		string mmlText = MmlTextLoader.LoadAsCombinedMmlFromPath(mmlPath);
		MmlSong song = MmlParser.Parse(mmlText);
		var oursNotes = MmlTimingConverter.ToMidiEvents(song, opt)
			.Where(e => e.IsNoteOn)
			.ToList();
		List<MidiNoteEvent> refEvents = MidiReader.ReadNoteEventsWithSeconds(File.ReadAllBytes(midPath));

		Console.WriteLine($"ref events: {refEvents.Count}, ours events: {oursNotes.Count}");
		Console.WriteLine($"ref note-ons: {refEvents.Count(e => e.IsNoteOn)}, ours note-ons: {oursNotes.Count}");
		Console.WriteLine();

		var perChannel = MidiComparer.CompareNoteOnsByIndex(oursNotes, refEvents);
		foreach (var row in perChannel.OrderBy(r => r.Channel))
		{
			Console.WriteLine(
				$"ch{row.Channel}: ours={row.OursCount} ref={row.RefCount} matched={row.Matched} " +
				$"maxAbs={row.MaxAbsErrorSeconds:F6}s meanAbs={row.MeanAbsErrorSeconds:F6}s " +
				$"pitchMismatch={row.PitchMismatchCount}");
		}

		var oursByCh = oursNotes
			.GroupBy(e => e.Channel)
			.ToDictionary(g => g.Key, g => g.OrderBy(x => x.TimeSeconds).ThenBy(x => x.Note).ToList());
		var refByCh = refEvents
			.Where(e => e.IsNoteOn)
			.GroupBy(e => e.Channel)
			.ToDictionary(g => g.Key, g => g.OrderBy(x => x.TimeSeconds).ThenBy(x => x.Note).ToList());
		foreach (var row in perChannel.Where(r => r.PitchMismatchCount != 0).OrderBy(r => r.Channel))
		{
			if (!oursByCh.TryGetValue(row.Channel, out var o) || !refByCh.TryGetValue(row.Channel, out var r)) continue;
			int matched = Math.Min(o.Count, r.Count);
			int shown = 0;
			for (int i = 0; i < matched && shown < 5; i++)
			{
				if (o[i].Note == r[i].Note) continue;
				Console.WriteLine($"  ch{row.Channel} mismatch#{shown + 1}: t={o[i].TimeSeconds:F6}s ours={o[i].Note} ref={r[i].Note}");
				shown++;
			}
		}

		Console.WriteLine();
		Console.WriteLine("Timing (pitch ignored; insertion/deletion tolerant):");
		var timing = MidiTimingComparer.CompareNoteOnTimingByChannel(oursNotes, refEvents);
		foreach (var row in timing.OrderBy(r => r.Channel))
		{
			Console.WriteLine(
				$"ch{row.Channel}: ours={row.OursCount} ref={row.RefCount} matched={row.Matched} " +
				$"missing={row.Missing} extra={row.Extra} tol={row.MatchToleranceSeconds:F4}s " +
				$"maxAbs={row.MaxAbsErrorSeconds:F6}s meanAbs={row.MeanAbsErrorSeconds:F6}s " +
				$"offset={row.OffsetSeconds:+0.000000;-0.000000;0.000000}s drift={row.Slope:P6}");
			if (row.FirstMismatchSeconds is not null)
			{
				Console.WriteLine($"  ch{row.Channel} first gap at ~{row.FirstMismatchSeconds.Value:F6}s");
			}
		}

		Console.WriteLine();
		Console.WriteLine($"overall: matched={perChannel.Sum(r => r.Matched)}, pitchMismatch={perChannel.Sum(r => r.PitchMismatchCount)}");

		bool ok = perChannel.All(r => r.OursCount == r.RefCount && r.PitchMismatchCount == 0);
		return ok ? 0 : 1;
	}

	private static bool TryParseOptions(string[] args, out MmlCliOptions opt, out bool noPrompt, out string? inputPath, out string? outputPath)
	{
		opt = new MmlCliOptions(GlobalTempo: true, NoteNumberOffset: 0);
		noPrompt = false;
		inputPath = null;
		outputPath = null;

		var rest = new List<string>();
		for (int i = 1; i < args.Length; i++)
		{
			string a = args[i];
			if (a.Equals("--no-prompt", StringComparison.OrdinalIgnoreCase))
			{
				noPrompt = true;
				continue;
			}
			if (a.Equals("--global-tempo", StringComparison.OrdinalIgnoreCase))
			{
				opt = opt with { GlobalTempo = true };
				continue;
			}
			if (a.Equals("--track-tempo", StringComparison.OrdinalIgnoreCase))
			{
				opt = opt with { GlobalTempo = false };
				continue;
			}
			if (a.Equals("--n-offset", StringComparison.OrdinalIgnoreCase))
			{
				if (i + 1 >= args.Length) return false;
				if (!int.TryParse(args[++i], out int v)) return false;
				opt = opt with { NoteNumberOffset = v };
				continue;
			}
			rest.Add(a);
		}

		string cmd = args.Length > 0 ? args[0] : string.Empty;
		if (cmd.Equals("compare-midi", StringComparison.OrdinalIgnoreCase))
		{
			// compare-midi allows: [input.mml] [reference.mid]
			if (rest.Count > 2) return false;
			if (rest.Count == 1)
			{
				if (rest[0].EndsWith(".mid", StringComparison.OrdinalIgnoreCase))
				{
					outputPath = rest[0];
				}
				else
				{
					inputPath = rest[0];
				}
			}
			else if (rest.Count == 2)
			{
				inputPath = rest[0];
				outputPath = rest[1];
			}
			return true;
		}

		// export-midi allows: [input.mml] [out.mid]
		if (rest.Count > 2) return false;
		if (rest.Count == 1)
		{
			// If it looks like a MIDI output path, treat it as out.mid.
			if (rest[0].EndsWith(".mid", StringComparison.OrdinalIgnoreCase))
			{
				outputPath = rest[0];
			}
			else
			{
				inputPath = rest[0];
			}
		}
		else if (rest.Count == 2)
		{
			inputPath = rest[0];
			outputPath = rest[1];
		}
		return true;
	}
}

internal readonly record struct MidiNoteEvent(bool IsNoteOn, byte Channel, byte Note, float TimeSeconds);

internal readonly record struct MmlCliOptions(bool GlobalTempo, int NoteNumberOffset);

internal static class MmlTimingConverter
{
	public static List<MidiNoteEvent> ToMidiEvents(MmlSong song, MmlCliOptions opt)
	{
		var tempoMap = opt.GlobalTempo
			? BuildGlobalTempoMap(song)
			: null;

		var all = new List<MidiNoteEvent>();
		for (int ch = 0; ch < song.Tracks.Count; ch++)
		{
			var track = song.Tracks[ch];
			var localTempo = tempoMap ?? BuildTempoMap(track);
			var noteEvents = BuildBeatNoteEvents(track, (byte)ch, opt.NoteNumberOffset);
			foreach (var e in noteEvents)
			{
				float sec = (float)SecondsAtBeat(e.Beat, localTempo);
				all.Add(new MidiNoteEvent(e.IsNoteOn, (byte)ch, e.Note, sec));
			}
		}

		all.Sort(static (a, b) => a.TimeSeconds.CompareTo(b.TimeSeconds));
		return all;
	}

	private readonly record struct BeatNoteEvent(bool IsNoteOn, byte Note, double Beat);

	private static List<BeatNoteEvent> BuildBeatNoteEvents(MmlTrack track, byte channel, int noteNumberOffset)
	{
		var result = new List<BeatNoteEvent>();
		var activeTies = new Dictionary<byte, (double startBeat, double lengthBeats)>();
		double beat = 0;

		foreach (MmlEvent ev in track.Events)
		{
			switch (ev)
			{
				case MmlRestEvent r:
					beat += r.LengthBeats;
					break;

				case MmlNoteEvent n:
					HandleNote(n.Pitch, n.LengthBeats, n.TieFromPrevious, n.TieToNext);
					beat += n.LengthBeats;
					break;

				case MmlNoteNumberEvent nn:
					byte note = ClampToMidi((int)nn.NoteNumber + noteNumberOffset);
					HandleNote(note, nn.LengthBeats, nn.TieFromPrevious, nn.TieToNext);
					beat += nn.LengthBeats;
					break;
			}
		}

		foreach (var kv in activeTies)
		{
			double start = kv.Value.startBeat;
			double end = start + kv.Value.lengthBeats;
			result.Add(new BeatNoteEvent(true, kv.Key, start));
			result.Add(new BeatNoteEvent(false, kv.Key, end));
		}

		result.Sort(static (a, b) => a.Beat.CompareTo(b.Beat));
		return result;

		void HandleNote(byte midiNote, float lengthBeats, bool tieFromPrev, bool tieToNext)
		{
			double len = lengthBeats;
			if (tieFromPrev && activeTies.TryGetValue(midiNote, out var cur))
			{
				cur.lengthBeats += len;
				activeTies[midiNote] = cur;
				if (!tieToNext)
				{
					double start = cur.startBeat;
					double end = start + cur.lengthBeats;
					result.Add(new BeatNoteEvent(true, midiNote, start));
					result.Add(new BeatNoteEvent(false, midiNote, end));
					activeTies.Remove(midiNote);
				}
				return;
			}

			if (tieToNext)
			{
				activeTies[midiNote] = (beat, len);
				return;
			}

			result.Add(new BeatNoteEvent(true, midiNote, beat));
			result.Add(new BeatNoteEvent(false, midiNote, beat + len));
		}
	}

	private static byte ClampToMidi(int note)
		=> (byte)Math.Clamp(note, 0, 127);

	private readonly record struct TempoPoint(double Beat, float Bpm, double SecondsAtBeat);

	private static List<TempoPoint> BuildTempoMap(MmlTrack track)
	{
		var points = new List<(double beat, float bpm)>();
		double beat = 0;
		foreach (MmlEvent ev in track.Events)
		{
			switch (ev)
			{
				case MmlSetTempoEvent t:
					points.Add((beat, t.Bpm));
					break;
				case MmlRestEvent r:
					beat += r.LengthBeats;
					break;
				case MmlNoteEvent n:
					beat += n.LengthBeats;
					break;
				case MmlNoteNumberEvent nn:
					beat += nn.LengthBeats;
					break;
			}
		}

		if (points.Count == 0 || points[0].beat != 0)
		{
			points.Insert(0, (0, 120));
		}

		var result = new List<TempoPoint>(points.Count);
		double seconds = 0;
		double lastBeat = points[0].beat;
		float lastBpm = points[0].bpm;
		result.Add(new TempoPoint(lastBeat, lastBpm, seconds));
		for (int i = 1; i < points.Count; i++)
		{
			double b = points[i].beat;
			double deltaBeats = b - lastBeat;
			seconds += deltaBeats * (60.0 / lastBpm);
			lastBeat = b;
			lastBpm = points[i].bpm;
			result.Add(new TempoPoint(lastBeat, lastBpm, seconds));
		}
		return result;
	}

	private static List<TempoPoint> BuildGlobalTempoMap(MmlSong song)
	{
		var points = new List<(double beat, float bpm)>();
		foreach (var track in song.Tracks)
		{
			double beat = 0;
			foreach (MmlEvent ev in track.Events)
			{
				switch (ev)
				{
					case MmlSetTempoEvent t:
						points.Add((beat, t.Bpm));
						break;
					case MmlRestEvent r:
						beat += r.LengthBeats;
						break;
					case MmlNoteEvent n:
						beat += n.LengthBeats;
						break;
					case MmlNoteNumberEvent nn:
						beat += nn.LengthBeats;
						break;
				}
			}
		}

		if (points.Count == 0)
		{
			points.Add((0, 120));
		}

		points.Sort(static (a, b) => a.beat.CompareTo(b.beat));
		if (points[0].beat != 0)
		{
			points.Insert(0, (0, 120));
		}

		var merged = new List<(double beat, float bpm)>(points.Count);
		for (int i = 0; i < points.Count; i++)
		{
			var p = points[i];
			if (merged.Count != 0 && merged[^1].beat == p.beat)
			{
				merged[^1] = p;
			}
			else
			{
				merged.Add(p);
			}
		}

		var result = new List<TempoPoint>(merged.Count);
		double seconds = 0;
		double lastBeat = merged[0].beat;
		float lastBpm = merged[0].bpm;
		result.Add(new TempoPoint(lastBeat, lastBpm, seconds));
		for (int i = 1; i < merged.Count; i++)
		{
			double b = merged[i].beat;
			double deltaBeats = b - lastBeat;
			seconds += deltaBeats * (60.0 / lastBpm);
			lastBeat = b;
			lastBpm = merged[i].bpm;
			result.Add(new TempoPoint(lastBeat, lastBpm, seconds));
		}
		return result;
	}

	private static double SecondsAtBeat(double beat, List<TempoPoint> map)
	{
		int idx = 0;
		for (int i = 0; i < map.Count; i++)
		{
			if (map[i].Beat <= beat) idx = i;
			else break;
		}

		TempoPoint p = map[idx];
		double deltaBeats = beat - p.Beat;
		return p.SecondsAtBeat + deltaBeats * (60.0 / p.Bpm);
	}
}

internal static class SimpleMidiWriter
{
	public static byte[] WriteFromSecondsEvents(List<MidiNoteEvent> events)
	{
		// Extremely simple SMF0 writer, fixed PPQ and tempo.
		const ushort ppq = 480;
		const int tempoUsPerQn = 500_000; // 120 BPM

		// Convert seconds to ticks using fixed tempo.
		var evs = new List<(int tick, byte[] data)>();
		foreach (var e in events)
		{
			int tick = (int)Math.Round(e.TimeSeconds * (1_000_000.0 / tempoUsPerQn) * ppq);
			byte status = (byte)((e.IsNoteOn ? 0x90 : 0x80) | (e.Channel & 0x0F));
			evs.Add((tick, new[] { status, e.Note, (byte)(e.IsNoteOn ? 100 : 0) }));
		}
		evs.Sort(static (a, b) => a.tick.CompareTo(b.tick));

		using var ms = new MemoryStream();
		WriteAscii(ms, "MThd");
		WriteU32(ms, 6);
		WriteU16(ms, 0); // format 0
		WriteU16(ms, 1); // tracks
		WriteU16(ms, ppq);

		using var track = new MemoryStream();
		// tempo meta
		WriteVarLen(track, 0);
		track.WriteByte(0xFF);
		track.WriteByte(0x51);
		track.WriteByte(0x03);
		track.WriteByte((byte)((tempoUsPerQn >> 16) & 0xFF));
		track.WriteByte((byte)((tempoUsPerQn >> 8) & 0xFF));
		track.WriteByte((byte)(tempoUsPerQn & 0xFF));

		int lastTick = 0;
		foreach (var ev in evs)
		{
			int delta = ev.tick - lastTick;
			if (delta < 0) delta = 0;
			WriteVarLen(track, delta);
			track.Write(ev.data, 0, ev.data.Length);
			lastTick = ev.tick;
		}

		// end of track
		WriteVarLen(track, 0);
		track.WriteByte(0xFF);
		track.WriteByte(0x2F);
		track.WriteByte(0x00);

		byte[] trackBytes = track.ToArray();
		WriteAscii(ms, "MTrk");
		WriteU32(ms, (uint)trackBytes.Length);
		ms.Write(trackBytes, 0, trackBytes.Length);

		return ms.ToArray();
	}

	private static void WriteAscii(Stream s, string text)
	{
		byte[] bytes = Encoding.ASCII.GetBytes(text);
		s.Write(bytes, 0, bytes.Length);
	}

	private static void WriteU16(Stream s, ushort v)
	{
		Span<byte> tmp = stackalloc byte[2];
		BinaryPrimitives.WriteUInt16BigEndian(tmp, v);
		s.Write(tmp);
	}

	private static void WriteU32(Stream s, uint v)
	{
		Span<byte> tmp = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(tmp, v);
		s.Write(tmp);
	}

	private static void WriteVarLen(Stream s, int value)
	{
		uint v = (uint)value;
		Span<byte> buf = stackalloc byte[5];
		int n = 0;
		buf[n++] = (byte)(v & 0x7F);
		while ((v >>= 7) != 0)
		{
			buf[n++] = (byte)((v & 0x7F) | 0x80);
		}
		for (int i = n - 1; i >= 0; i--) s.WriteByte(buf[i]);
	}
}

internal static class MidiReader
{
	public static List<MidiNoteEvent> ReadNoteEventsWithSeconds(ReadOnlySpan<byte> bytes)
	{
		// Minimal SMF parser for note on/off. Assumes single tempo.
		var r = new MidiSpanReader(bytes);
		if (r.ReadFourCC() != "MThd") throw new InvalidDataException("Invalid MIDI header.");
		uint hdrLen = r.ReadU32BE();
		ushort format = r.ReadU16BE();
		ushort tracks = r.ReadU16BE();
		ushort division = r.ReadU16BE();
		r.Skip((int)hdrLen - 6);
		if (division == 0) throw new InvalidDataException("Invalid division.");

		int tempoUsPerQn = 500_000;
		var result = new List<MidiNoteEvent>();
		for (int t = 0; t < tracks; t++)
		{
			if (r.ReadFourCC() != "MTrk") throw new InvalidDataException("Missing MTrk.");
			uint len = r.ReadU32BE();
			ReadOnlySpan<byte> trk = r.ReadSpan((int)len);
			ParseTrack(trk, division, ref tempoUsPerQn, result);
		}
		result.Sort(static (a, b) => a.TimeSeconds.CompareTo(b.TimeSeconds));
		return result;
	}

	private static void ParseTrack(ReadOnlySpan<byte> bytes, ushort division, ref int tempoUsPerQn, List<MidiNoteEvent> dst)
	{
		var r = new MidiSpanReader(bytes);
		int tick = 0;
		byte running = 0;
		while (!r.End)
		{
			int delta = r.ReadVarLen();
			tick += delta;

			byte status = r.ReadByte();
			if (status < 0x80)
			{
				// running status
				r.UnreadByte();
				status = running;
			}
			else
			{
				running = status;
			}

			if (status == 0xFF)
			{
				byte metaType = r.ReadByte();
				int mlen = r.ReadVarLen();
				if (metaType == 0x51 && mlen == 3)
				{
					int a = r.ReadByte();
					int b = r.ReadByte();
					int c = r.ReadByte();
					tempoUsPerQn = (a << 16) | (b << 8) | c;
				}
				else
				{
					r.Skip(mlen);
				}
				continue;
			}
			if (status == 0xF0 || status == 0xF7)
			{
				int slen = r.ReadVarLen();
				r.Skip(slen);
				continue;
			}

			byte hi = (byte)(status & 0xF0);
			byte ch = (byte)(status & 0x0F);
			if (hi == 0x90)
			{
				byte note = r.ReadByte();
				byte vel = r.ReadByte();
				bool on = vel != 0;
				float sec = TicksToSeconds(tick, division, tempoUsPerQn);
				dst.Add(new MidiNoteEvent(on, ch, note, sec));
				continue;
			}
			if (hi == 0x80)
			{
				byte note = r.ReadByte();
				r.ReadByte();
				float sec = TicksToSeconds(tick, division, tempoUsPerQn);
				dst.Add(new MidiNoteEvent(false, ch, note, sec));
				continue;
			}

			// Skip other channel messages.
			int dataLen = hi switch
			{
				0xC0 or 0xD0 => 1,
				_ => 2,
			};
			r.Skip(dataLen);
		}
	}

	private static float TicksToSeconds(int tick, ushort division, int tempoUsPerQn)
	{
		double qn = tick / (double)division;
		double sec = qn * (tempoUsPerQn / 1_000_000.0);
		return (float)sec;
	}

	private ref struct MidiSpanReader
	{
		private ReadOnlySpan<byte> _span;
		private int _pos;

		public MidiSpanReader(ReadOnlySpan<byte> span)
		{
			_span = span;
			_pos = 0;
		}

		public bool End => _pos >= _span.Length;

		public void Skip(int n) => _pos = Math.Min(_pos + n, _span.Length);

		public byte ReadByte()
		{
			if ((uint)_pos >= (uint)_span.Length) return 0;
			return _span[_pos++];
		}

		public void UnreadByte()
		{
			if (_pos > 0) _pos--;
		}

		public ReadOnlySpan<byte> ReadSpan(int n)
		{
			int take = Math.Min(n, _span.Length - _pos);
			var s = _span.Slice(_pos, take);
			_pos += take;
			return s;
		}

		public string ReadFourCC()
		{
			return Encoding.ASCII.GetString(ReadSpan(4));
		}

		public ushort ReadU16BE()
		{
			var s = ReadSpan(2);
			return BinaryPrimitives.ReadUInt16BigEndian(s);
		}

		public uint ReadU32BE()
		{
			var s = ReadSpan(4);
			return BinaryPrimitives.ReadUInt32BigEndian(s);
		}

		public int ReadVarLen()
		{
			int value = 0;
			for (int i = 0; i < 4; i++)
			{
				byte b = ReadByte();
				value = (value << 7) | (b & 0x7F);
				if ((b & 0x80) == 0) break;
			}
			return value;
		}
	}
}

internal static class MidiComparer
{
	public sealed record Row(byte Channel, int OursCount, int RefCount, int Matched, int PitchMismatchCount, double MaxAbsErrorSeconds, double MeanAbsErrorSeconds);

	public static List<Row> CompareNoteOnsByIndex(List<MidiNoteEvent> ours, List<MidiNoteEvent> reference)
	{
		var oursByCh = ours.Where(e => e.IsNoteOn)
			.GroupBy(e => e.Channel)
			.ToDictionary(g => g.Key, g => g.OrderBy(x => x.TimeSeconds).ThenBy(x => x.Note).ToList());
		var refByCh = reference.Where(e => e.IsNoteOn)
			.GroupBy(e => e.Channel)
			.ToDictionary(g => g.Key, g => g.OrderBy(x => x.TimeSeconds).ThenBy(x => x.Note).ToList());

		var channels = oursByCh.Keys.Union(refByCh.Keys).OrderBy(x => x).ToList();
		var rows = new List<Row>(channels.Count);
		foreach (byte ch in channels)
		{
			oursByCh.TryGetValue(ch, out var o);
			refByCh.TryGetValue(ch, out var r);
			o ??= new List<MidiNoteEvent>();
			r ??= new List<MidiNoteEvent>();

			int matched = Math.Min(o.Count, r.Count);
			int pitchMismatch = 0;
			double maxAbs = 0;
			double sumAbs = 0;
			for (int i = 0; i < matched; i++)
			{
				double err = o[i].TimeSeconds - r[i].TimeSeconds;
				double abs = Math.Abs(err);
				if (abs > maxAbs) maxAbs = abs;
				sumAbs += abs;
				if (o[i].Note != r[i].Note) pitchMismatch++;
			}

			double meanAbs = matched == 0 ? 0 : (sumAbs / matched);
			rows.Add(new Row(ch, o.Count, r.Count, matched, pitchMismatch, maxAbs, meanAbs));
		}

		return rows;
	}
}

internal static class MidiTimingComparer
{
	public sealed record Row(
		byte Channel,
		int OursCount,
		int RefCount,
		int Matched,
		int Missing,
		int Extra,
		double MatchToleranceSeconds,
		double MaxAbsErrorSeconds,
		double MeanAbsErrorSeconds,
		double OffsetSeconds,
		double Slope,
		double? FirstMismatchSeconds);

	public static List<Row> CompareNoteOnTimingByChannel(List<MidiNoteEvent> oursAll, List<MidiNoteEvent> refAll)
	{
		var oursByCh = oursAll.Where(e => e.IsNoteOn)
			.GroupBy(e => e.Channel)
			.ToDictionary(g => g.Key, g => g.OrderBy(x => x.TimeSeconds).ToList());
		var refByCh = refAll.Where(e => e.IsNoteOn)
			.GroupBy(e => e.Channel)
			.ToDictionary(g => g.Key, g => g.OrderBy(x => x.TimeSeconds).ToList());

		var channels = oursByCh.Keys.Union(refByCh.Keys).OrderBy(x => x).ToList();
		var rows = new List<Row>(channels.Count);
		foreach (byte ch in channels)
		{
			oursByCh.TryGetValue(ch, out var ours);
			refByCh.TryGetValue(ch, out var reference);
			ours ??= new List<MidiNoteEvent>();
			reference ??= new List<MidiNoteEvent>();

			rows.Add(Compare(ch, ours, reference));
		}
		return rows;
	}

	private static Row Compare(byte channel, List<MidiNoteEvent> ours, List<MidiNoteEvent> reference)
	{
		// Greedy time matching with tolerance based on local IOI.
		double tol = ComputeTolerance(reference);

		int i = 0;
		int j = 0;
		int matched = 0;
		int missing = 0;
		int extra = 0;
		double maxAbs = 0;
		double sumAbs = 0;
		double? firstMismatch = null;

		var pairs = new List<(double ours, double reference)>();
		while (i < ours.Count && j < reference.Count)
		{
			double ot = ours[i].TimeSeconds;
			double rt = reference[j].TimeSeconds;
			double diff = ot - rt;
			if (Math.Abs(diff) <= tol)
			{
				matched++;
				double abs = Math.Abs(diff);
				if (abs > maxAbs) maxAbs = abs;
				sumAbs += abs;
				pairs.Add((ot, rt));
				i++;
				j++;
				continue;
			}

			if (ot < rt)
			{
				extra++;
				if (firstMismatch is null) firstMismatch = ot;
				i++;
			}
			else
			{
				missing++;
				if (firstMismatch is null) firstMismatch = rt;
				j++;
			}
		}

		extra += (ours.Count - i);
		missing += (reference.Count - j);

		double meanAbs = matched == 0 ? 0 : (sumAbs / matched);
		(double offset, double slope) = FitLine(pairs);

		return new Row(
			channel,
			ours.Count,
			reference.Count,
			matched,
			missing,
			extra,
			tol,
			maxAbs,
			meanAbs,
			offset,
			slope,
			firstMismatch);
	}

	private static double ComputeTolerance(List<MidiNoteEvent> reference)
	{
		if (reference.Count < 2) return 0.02;
		double minIoi = double.PositiveInfinity;
		for (int i = 1; i < reference.Count; i++)
		{
			double d = reference[i].TimeSeconds - reference[i - 1].TimeSeconds;
			if (d > 0 && d < minIoi) minIoi = d;
		}
		if (!double.IsFinite(minIoi)) return 0.02;
		return Math.Clamp(minIoi * 0.25, 0.005, 0.05);
	}

	private static (double offset, double slope) FitLine(List<(double ours, double reference)> pairs)
	{
		// Fit: ours ~= offset + (1+slope) * reference
		// Report: offset and slope (drift) where slope is fractional drift.
		if (pairs.Count < 2) return (0, 0);

		double sumX = 0;
		double sumY = 0;
		double sumXX = 0;
		double sumXY = 0;
		for (int i = 0; i < pairs.Count; i++)
		{
			double x = pairs[i].reference;
			double y = pairs[i].ours;
			sumX += x;
			sumY += y;
			sumXX += x * x;
			sumXY += x * y;
		}

		double n = pairs.Count;
		double denom = n * sumXX - sumX * sumX;
		if (Math.Abs(denom) < 1e-12) return (0, 0);
		double a = (n * sumXY - sumX * sumY) / denom; // slope (absolute)
		double b = (sumY - a * sumX) / n; // intercept

		double drift = a - 1.0;
		return (b, drift);
	}
}
