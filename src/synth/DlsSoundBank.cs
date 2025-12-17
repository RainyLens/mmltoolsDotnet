using System;
using System.Buffers.Binary;
using System.Collections.Generic;

public sealed class DlsSoundBank
{
	public readonly record struct InstrumentInfo(byte Program, int RegionCount, string? Name);

	private sealed class Instrument
	{
		public uint Program;
		public string? Name;
		public float ReleaseSeconds;
		public readonly List<Region> Regions = new();
	}

	private readonly struct Region
	{
		public readonly byte KeyLow;
		public readonly byte KeyHigh;
		public readonly uint WaveIndex;
		public readonly byte UnityNote;
		public readonly short FineTuneCents;
		public readonly bool LoopEnabled;
		public readonly int LoopStartFrame;
		public readonly int LoopEndFrame;

		public Region(byte keyLow, byte keyHigh, uint waveIndex, byte unityNote, short fineTuneCents, bool loopEnabled, int loopStartFrame, int loopEndFrame)
		{
			KeyLow = keyLow;
			KeyHigh = keyHigh;
			WaveIndex = waveIndex;
			UnityNote = unityNote;
			FineTuneCents = fineTuneCents;
			LoopEnabled = loopEnabled;
			LoopStartFrame = loopStartFrame;
			LoopEndFrame = loopEndFrame;
		}
	}

	public readonly record struct SampleSpec(
		CachedPcmFloatWave Wave,
		double PitchRatio,
		bool LoopEnabled,
		int LoopStartFrame,
		int LoopEndFrame,
		float ReleaseSeconds);

	private readonly DlsFile _dls;
	private readonly Dictionary<uint, CachedPcmFloatWave> _waveCache = new();
	private readonly Instrument?[] _byProgram = new Instrument?[128];
	private readonly List<Instrument> _instruments = new();

	private DlsSoundBank(DlsFile dls)
	{
		_dls = dls;
	}

	public static DlsSoundBank Create(DlsFile dls)
	{
		ArgumentNullException.ThrowIfNull(dls);

		var bank = new DlsSoundBank(dls);
		bank.LoadInstruments();
		return bank;
	}

	public bool TryGetSample(byte program, byte midiNote, out SampleSpec sample)
	{
		sample = default;

		Instrument? ins = _byProgram[program];
		if (ins is null)
		{
			if (_instruments.Count == 0) return false;
			ins = _instruments[0];
		}

		for (int i = 0; i < ins.Regions.Count; i++)
		{
			Region r = ins.Regions[i];
			if (midiNote < r.KeyLow || midiNote > r.KeyHigh) continue;

			if (!TryGetWave(r.WaveIndex, out CachedPcmFloatWave wave)) return false;

			double semitones = (midiNote - r.UnityNote) + (r.FineTuneCents / 100.0);
			double pitchRatio = Math.Pow(2.0, semitones / 12.0);
			float rel = r.LoopEnabled ? ins.ReleaseSeconds : 0.0f;
			sample = new SampleSpec(wave, pitchRatio, r.LoopEnabled, r.LoopStartFrame, r.LoopEndFrame, rel);
			return true;
		}

		return false;
	}

	public IReadOnlyList<InstrumentInfo> GetInstruments()
	{
		var list = new List<InstrumentInfo>(_instruments.Count);
		for (int i = 0; i < _instruments.Count; i++)
		{
			Instrument ins = _instruments[i];
			byte program = (byte)Math.Clamp((int)ins.Program, 0, 127);
			list.Add(new InstrumentInfo(program, ins.Regions.Count, ins.Name));
		}
		return list;
	}

	/// <summary>
	/// Tries to resolve an instrument program from a user-facing name (e.g. a zip part name like "piano1").
	/// Matching is case-insensitive and uses a simple normalization (letters/digits only) with scoring.
	/// </summary>
	public bool TryResolveProgramByName(string? query, out InstrumentInfo match)
	{
		match = default;
		if (string.IsNullOrWhiteSpace(query)) return false;
		if (_instruments.Count == 0) return false;

		string q = NormalizeName(StripTrailingDigits(query!));
		if (q.Length == 0) return false;

		int bestScore = 0;
		Instrument? best = null;
		for (int i = 0; i < _instruments.Count; i++)
		{
			Instrument ins = _instruments[i];
			if (string.IsNullOrWhiteSpace(ins.Name)) continue;
			string n = NormalizeName(ins.Name!);
			if (n.Length == 0) continue;

			int score = 0;
			if (n.Equals(q, StringComparison.Ordinal)) score = 300;
			else if (n.StartsWith(q, StringComparison.Ordinal)) score = 200;
			else if (n.Contains(q, StringComparison.Ordinal)) score = 100;

			if (score == 0) continue;

			// Prefer fewer regions only as a very weak tie-breaker? (not reliable)
			// Keep it deterministic: score first, then program.
			if (best is null || score > bestScore || (score == bestScore && ins.Program < best.Program))
			{
				bestScore = score;
				best = ins;
			}
		}

		if (best is null) return false;
		match = new InstrumentInfo((byte)Math.Clamp((int)best.Program, 0, 127), best.Regions.Count, best.Name);
		return true;
	}

	private static string StripTrailingDigits(string s)
	{
		int end = s.Length;
		while (end > 0 && char.IsDigit(s[end - 1])) end--;
		return end == s.Length ? s : s.Substring(0, end);
	}

	private static string NormalizeName(string s)
	{
		// Keep letters/digits only, lower-cased.
		Span<char> tmp = s.Length <= 256 ? stackalloc char[s.Length] : new char[s.Length];
		int w = 0;
		for (int i = 0; i < s.Length; i++)
		{
			char c = s[i];
			if (char.IsLetterOrDigit(c))
			{
				tmp[w++] = char.ToLowerInvariant(c);
			}
		}
		return new string(tmp.Slice(0, w));
	}

	private bool TryGetWave(uint waveIndex, out CachedPcmFloatWave wave)
	{
		if (_waveCache.TryGetValue(waveIndex, out wave!)) return true;

		if (!DlsWavePool.TryGetWavePcmByIndex(_dls, waveIndex, out DlsPcmWave pcm))
		{
			wave = null!;
			return false;
		}

		if (!CachedPcmFloatWave.TryCreate(pcm, out wave!))
		{
			wave = null!;
			return false;
		}

		_waveCache[waveIndex] = wave;
		return true;
	}

	private void LoadInstruments()
	{
		// Root LIST "lins" contains LIST "ins " entries.
		if (!_dls.TryGetRootListChildrenMemory("lins", out ReadOnlyMemory<byte> linsChildren))
		{
			return;
		}

		foreach (var chunk in new ChunkMemoryEnumerator(linsChildren, resyncOnError: true))
		{
			if (chunk.Id != Consts.LIST) continue;
			ReadOnlyMemory<byte> payload = chunk.Data;
			if (payload.Length < 4) continue;

			uint typeValue = BinaryPrimitives.ReadUInt32LittleEndian(payload.Span);
			var typeId = new FourCC(typeValue);
			if (typeId != "ins ") continue;

			ReadOnlySpan<byte> insChildren = payload.Slice(4).Span;
			var insContainer = new RiffContainer(Consts.LIST, typeId, insChildren);

			if (!DlsInstrument.TryGetHeader(insContainer, out DlsInstrumentHeader header)) continue;
			string? name = null;
			if (DlsInstrument.TryGetName(insContainer, out string n)) name = n;

			float releaseSeconds = 0.0f;
			if (DlsInstrument.TryGetEg1ReleaseTimeCents(insContainer, out int timecents))
			{
				double sec = DlsArticulation.TimecentsToSeconds(timecents);
				// Keep sane bounds; we only apply this to looped samples.
				sec = Math.Clamp(sec, 0.0, 8.0);
				releaseSeconds = (float)sec;
			}

			Instrument ins = new() { Program = header.Program, Name = name, ReleaseSeconds = releaseSeconds };
			foreach (var regionContainer in DlsInstrument.EnumerateRegions(insContainer))
			{
				if (!DlsRegion.TryGetHeader(regionContainer, out DlsRegionHeader rgnh)) continue;
				if (!DlsRegion.TryGetWaveLink(regionContainer, out DlsWaveLink wlnk)) continue;

				byte keyLow = (byte)Math.Clamp((int)rgnh.KeyLow, 0, 127);
				byte keyHigh = (byte)Math.Clamp((int)rgnh.KeyHigh, 0, 127);

				byte unityNote = 60;
				short fineTune = 0;
				bool loopEnabled = false;
				int loopStart = 0;
				int loopEnd = 0;

				if (DlsRegion.TryGetWaveSample(regionContainer, out DlsWaveSample wsmp))
				{
					unityNote = (byte)Math.Clamp((int)wsmp.UnityNote, 0, 127);
					fineTune = wsmp.FineTune;
					if (wsmp.HasLoop0 && wsmp.Loop0.Length != 0)
					{
						loopEnabled = true;
						loopStart = unchecked((int)wsmp.Loop0.Start);
						loopEnd = unchecked((int)(wsmp.Loop0.Start + wsmp.Loop0.Length));
					}
				}

				ins.Regions.Add(new Region(keyLow, keyHigh, wlnk.TableIndex, unityNote, fineTune, loopEnabled, loopStart, loopEnd));
			}

			_instruments.Add(ins);
			if (header.Program <= 127u)
			{
				byte program = (byte)header.Program;
				_byProgram[program] ??= ins;
			}
		}
	}
}
