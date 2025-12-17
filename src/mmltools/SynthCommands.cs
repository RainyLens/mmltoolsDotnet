using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using mml;

internal static class SynthCommands
{
	public static int Run(string[] args)
	{
		if (args.Length == 0)
		{
			PrintUsage();
			return 2;
		}

		// Allow both:
		//   mml-tools synth render ...
		//   mml-tools synth <dls> <mml> <out.wav> ...
		if (args[0].Equals("render", StringComparison.OrdinalIgnoreCase))
		{
			args = Slice(args, 1);
		}

		if (args.Length > 6)
		{
			PrintUsage();
			return 2;
		}

		bool globalTempo = true;
		bool noPrompt = false;
		bool debugTracks = false;
		int maxVoices = 128;
		float masterGain = 0.35f;
		bool softClip = true;
		double highPassHz = 0.0;
		double seconds = -1;
		var positional = new System.Collections.Generic.List<string>();
		for (int i = 0; i < args.Length; i++)
		{
			string a = args[i];
			if (a.Equals("--track-tempo", StringComparison.OrdinalIgnoreCase))
			{
				globalTempo = false;
				continue;
			}
			if (a.Equals("--no-prompt", StringComparison.OrdinalIgnoreCase))
			{
				noPrompt = true;
				continue;
			}
			if (a.Equals("--debug-tracks", StringComparison.OrdinalIgnoreCase))
			{
				debugTracks = true;
				continue;
			}
			if (a.Equals("--no-soft-clip", StringComparison.OrdinalIgnoreCase))
			{
				softClip = false;
				continue;
			}
			if (a.Equals("--hpf", StringComparison.OrdinalIgnoreCase) || a.Equals("--highpass", StringComparison.OrdinalIgnoreCase))
			{
				if (i + 1 >= args.Length)
				{
					Console.Error.WriteLine("--hpf requires a number (Hz). Use 0 to disable.");
					return 2;
				}
				if (!double.TryParse(args[i + 1], out highPassHz) || highPassHz < 0 || double.IsNaN(highPassHz) || double.IsInfinity(highPassHz))
				{
					Console.Error.WriteLine("--hpf must be a finite number >= 0.");
					return 2;
				}
				i++;
				continue;
			}
			if (a.StartsWith("--hpf=", StringComparison.OrdinalIgnoreCase))
			{
				string v = a.Substring("--hpf=".Length);
				if (!double.TryParse(v, out highPassHz) || highPassHz < 0 || double.IsNaN(highPassHz) || double.IsInfinity(highPassHz))
				{
					Console.Error.WriteLine("--hpf must be a finite number >= 0.");
					return 2;
				}
				continue;
			}
			if (a.Equals("--gain", StringComparison.OrdinalIgnoreCase) || a.Equals("--master-gain", StringComparison.OrdinalIgnoreCase))
			{
				if (i + 1 >= args.Length)
				{
					Console.Error.WriteLine("--gain requires a number.");
					return 2;
				}
				if (!float.TryParse(args[i + 1], out masterGain) || masterGain < 0 || !float.IsFinite(masterGain))
				{
					Console.Error.WriteLine("--gain must be a finite number >= 0.");
					return 2;
				}
				i++;
				continue;
			}
			if (a.StartsWith("--gain=", StringComparison.OrdinalIgnoreCase))
			{
				string v = a.Substring("--gain=".Length);
				if (!float.TryParse(v, out masterGain) || masterGain < 0 || !float.IsFinite(masterGain))
				{
					Console.Error.WriteLine("--gain must be a finite number >= 0.");
					return 2;
				}
				continue;
			}
			if (a.Equals("--voices", StringComparison.OrdinalIgnoreCase))
			{
				if (i + 1 >= args.Length)
				{
					Console.Error.WriteLine("--voices requires a number.");
					return 2;
				}
				if (!int.TryParse(args[i + 1], out maxVoices) || maxVoices <= 0)
				{
					Console.Error.WriteLine("--voices must be a positive integer.");
					return 2;
				}
				i++;
				continue;
			}
			if (a.StartsWith("--voices=", StringComparison.OrdinalIgnoreCase))
			{
				string v = a.Substring("--voices=".Length);
				if (!int.TryParse(v, out maxVoices) || maxVoices <= 0)
				{
					Console.Error.WriteLine("--voices must be a positive integer.");
					return 2;
				}
				continue;
			}
			positional.Add(a);
		}

		string? dlsPath = null;
		string? mmlArg = null;
		string? outWavPath = null;

		// Positional parsing:
		//  - optional dlsPath (ends with .dls)
		//  - optional mmlArg
		//  - optional outWavPath (ends with .wav)
		//  - optional seconds (numeric)
		for (int i = 0; i < positional.Count; i++)
		{
			string a = positional[i];
			if (dlsPath is null && a.EndsWith(".dls", StringComparison.OrdinalIgnoreCase))
			{
				dlsPath = a;
				continue;
			}
			if (outWavPath is null && a.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
			{
				outWavPath = a;
				continue;
			}
			if (double.TryParse(a, out double s))
			{
				seconds = s;
				continue;
			}
			if (mmlArg is null)
			{
				mmlArg = a;
				continue;
			}

			Console.Error.WriteLine($"Unknown argument: {a}");
			PrintUsage();
			return 2;
		}

		if (dlsPath is null)
		{
			dlsPath = CliPick.PickFileFromExeDir(new[] { "*.dls" }, "DLS", noPrompt);
			if (dlsPath is null)
			{
				Console.Error.WriteLine("DLS file was omitted, and no .dls was found next to the executable.");
				return 2;
			}
		}
		if (mmlArg is null)
		{
			mmlArg = CliPick.PickFileFromExeDir(new[] { "*.mml", "*.txt", "*.zip" }, "MML", noPrompt);
			if (mmlArg is null)
			{
				Console.Error.WriteLine("MML input was omitted, and no .mml/.txt/.zip was found next to the executable.");
				return 2;
			}
		}

		dlsPath = CliPath.ResolveExistingFile(dlsPath);
		if (!File.Exists(dlsPath))
		{
			Console.Error.WriteLine("DLS file not found.");
			return 2;
		}
		if (seconds is 0 or < -1)
		{
			Console.Error.WriteLine("seconds must be > 0 (or omit).\n");
			PrintUsage();
			return 2;
		}

		// Load DLS once and reuse for both instrument mapping and rendering.
		byte[] dlsBytes = File.ReadAllBytes(dlsPath);
		var dls = DlsFile.Parse(dlsBytes, resyncOnError: true);
		DlsSoundBank bank = DlsSoundBank.Create(dls);

		string mmlResolved = CliPath.ResolveExistingFile(mmlArg);
		bool mmlIsFile = File.Exists(mmlResolved);
		if (outWavPath is null)
		{
			if (!mmlIsFile)
			{
				Console.Error.WriteLine("out.wav was omitted, but input is not a file path.");
				PrintUsage();
				return 2;
			}
			outWavPath = CliPath.DefaultOutPath(mmlResolved, ".wav");
		}

		string mmlText;
		byte[]? programByChannel = null;
		if (mmlIsFile && mmlResolved.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
		{
			var pkg = MmlZipPackageLoader.LoadFromZipFile(mmlResolved);
			if (!pkg.Success)
			{
				foreach (var d in pkg.Diagnostics)
				{
					Console.Error.WriteLine(d);
				}
				return 1;
			}
			(mmlText, programByChannel) = ConvertPackageToCombinedMmlAndPrograms(pkg, bank, noPrompt);
		}
		else
		{
			mmlText = mmlIsFile
				? MmlTextLoader.LoadAsCombinedMmlFromPath(mmlResolved)
				: MmlTextLoader.LoadAsCombinedMmlFromArg(mmlArg);
		}

		byte program = 0;
		if (programByChannel is null)
		{
			// Non-zip input: keep the current behavior.
			program = PromptForInstrumentProgram(bank, noPrompt);
		}

		MmlSong song = MmlParser.Parse(mmlText);
		TimedMmlSequence seq = globalTempo
			? MmlToTimedSequence.FromSong(song, MmlToTimedSequence.TempoPolicy.Global)
			: MmlToTimedSequence.FromSong(song, MmlToTimedSequence.TempoPolicy.PerTrack);

		if (debugTracks)
		{
			DumpTrackStats(seq, bank, programByChannel, program);
		}

		const int sampleRate = 48_000;
		var mixer = new SynthMixer(sampleRate, maxVoices: maxVoices);
		TimedMmlSequencer sequencer;
		if (programByChannel is not null)
		{
			sequencer = new TimedMmlSequencer(mixer, bank, seq, programByChannel, defaultProgram: 0);
		}
		else
		{
			sequencer = new TimedMmlSequencer(mixer, bank, seq, program);
		}

		double renderSeconds = seconds > 0
			? seconds
			: (seq.TotalDurationSeconds > 0 ? seq.TotalDurationSeconds + 0.25 : 5.0);

		int totalFrames = checked((int)Math.Ceiling(renderSeconds * sampleRate));
		WriteWav16Stereo(outWavPath, sequencer, sampleRate, totalFrames, masterGain, softClip, highPassHz);
		Console.WriteLine($"Wrote: {outWavPath} ({renderSeconds:F2}s, {sampleRate}Hz, stereo PCM16)");
		return 0;
	}

	private static void DumpTrackStats(TimedMmlSequence seq, DlsSoundBank bank, byte[]? programByChannel, byte defaultProgram)
	{
		const int maxChannels = 16;
		Span<byte> programs = stackalloc byte[maxChannels];
		for (int i = 0; i < maxChannels; i++) programs[i] = defaultProgram;
		if (programByChannel is not null)
		{
			int n = Math.Min(programByChannel.Length, maxChannels);
			for (int i = 0; i < n; i++) programs[i] = programByChannel[i];
		}

		int[] noteOnCount = new int[maxChannels];
		int[] sampleHit = new int[maxChannels];
		int[] sampleMiss = new int[maxChannels];
		int[] minNote = new int[maxChannels];
		int[] maxNote = new int[maxChannels];
		for (int i = 0; i < maxChannels; i++) { minNote[i] = 999; maxNote[i] = -1; }

		foreach (TimedMmlEvent e in seq.Events)
		{
			int ch = e.Channel & 0x0F;
			if (e.Type.Kind != TimedMmlEventTypeKind.NoteOn) continue;
			noteOnCount[ch]++;
			int note = e.Type.Note;
			if (note < minNote[ch]) minNote[ch] = note;
			if (note > maxNote[ch]) maxNote[ch] = note;

			byte prog = programs[ch];
			if (bank.TryGetSample(prog, (byte)note, out _)) sampleHit[ch]++;
			else sampleMiss[ch]++;
		}

		Console.WriteLine("=== Track diagnostics (by MIDI channel 0..15) ===");
		for (int ch = 0; ch < maxChannels; ch++)
		{
			if (noteOnCount[ch] == 0) continue;
			int mn = minNote[ch] == 999 ? -1 : minNote[ch];
			int mx = maxNote[ch];
			byte prog = programs[ch];
			Console.WriteLine($"ch{ch,2}: program={prog,3} NoteOn={noteOnCount[ch],6} noteRange=[{mn},{mx}] sampleHit={sampleHit[ch],6} miss={sampleMiss[ch],6}");
		}
		Console.WriteLine("===============================================");
	}

	private static (string CombinedMml, byte[] ProgramByChannel) ConvertPackageToCombinedMmlAndPrograms(
		MmlPackageLoadResult pkg,
		DlsSoundBank bank,
		bool noPrompt)
	{
		// Deterministic order: sort by part name.
		var parts = pkg.Parts.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToArray();
		int trackCount = parts.Length * 3;
		if (trackCount > 16)
		{
			throw new InvalidOperationException($"Too many tracks for current synth renderer: {trackCount} (max 16). Parts={parts.Length}.");
		}

		var tracks = new System.Collections.Generic.List<string>(parts.Length * 3);
		var programs = new byte[trackCount];
		var instruments = bank.GetInstruments();
		byte fallbackProgram = instruments.Count != 0 ? instruments[0].Program : (byte)0;

		foreach (var p in parts)
		{
			byte pProgram = ResolveProgramForPart(bank, p.Name, fallbackProgram, noPrompt);
			tracks.Add(p.Mml.Channel1);
			tracks.Add(p.Mml.Channel2);
			tracks.Add(p.Mml.Channel3);

			int baseIdx = (tracks.Count - 3);
			programs[baseIdx + 0] = pProgram;
			programs[baseIdx + 1] = pProgram;
			programs[baseIdx + 2] = pProgram;
		}

		return (string.Join(",", tracks) + ";", programs);
	}

	private static byte ResolveProgramForPart(DlsSoundBank bank, string partName, byte fallbackProgram, bool noPrompt)
	{
		// partName examples: piano1, violin2, flute
		if (bank.TryResolveProgramByName(partName, out DlsSoundBank.InstrumentInfo match))
		{
			string n = string.IsNullOrWhiteSpace(match.Name) ? "(no name)" : match.Name!;
			Console.WriteLine($"Auto instrument: part='{partName}' -> program={match.Program} name={n}");
			return match.Program;
		}

		if (noPrompt)
		{
			Console.WriteLine($"Auto instrument: part='{partName}' -> (no match) using program={fallbackProgram}");
			return fallbackProgram;
		}

		Console.WriteLine($"No instrument name match for part '{partName}'.");
		return PromptForInstrumentProgram(bank, noPrompt: false);
	}

	private static void PrintUsage()
	{
		Console.Error.WriteLine("Usage:");
		Console.Error.WriteLine("  mml-tools synth render [path-to-dls] [mml-or-mml.txt] [out.wav] [seconds] [--track-tempo] [--no-prompt] [--debug-tracks] [--voices N] [--gain X] [--no-soft-clip] [--hpf Hz]");
		Console.Error.WriteLine();
		Console.Error.WriteLine("Notes:");
		Console.Error.WriteLine("  - if out.wav is omitted, it defaults to out/<input>.wav (only when input is a file).");
		Console.Error.WriteLine("  - if DLS/MML args are omitted, scans the executable directory and prompts you to pick.");
		Console.Error.WriteLine("  - --no-prompt: skip prompts and select the first match.");
		Console.Error.WriteLine("  - --debug-tracks: print per-track note ranges and sample hit/miss counts.");
		Console.Error.WriteLine("  - --voices: max simultaneous voices (higher reduces dropped notes; default 128).");
		Console.Error.WriteLine("  - --gain: master gain applied before PCM16 conversion (default 0.35). Use 1.0 for raw output.");
		Console.Error.WriteLine("  - --no-soft-clip: disable soft clipping (default is enabled).");
		Console.Error.WriteLine("  - --hpf: high-pass filter cutoff in Hz (reduces low-frequency rumble / DC). Default 0 (off).");
		Console.Error.WriteLine("  - default: global tempo (3MLE-style). Use --track-tempo for legacy per-channel tempo.");
	}

	private static byte PromptForInstrumentProgram(DlsSoundBank bank, bool noPrompt)
	{
		var instruments = bank.GetInstruments();
		if (instruments.Count == 0)
		{
			return 0;
		}
		if (noPrompt)
		{
			return instruments[0].Program;
		}
		if (instruments.Count == 1)
		{
			return instruments[0].Program;
		}

		Console.WriteLine("Available instruments:");
		for (int i = 0; i < instruments.Count; i++)
		{
			var ins = instruments[i];
			string name = string.IsNullOrWhiteSpace(ins.Name) ? "(no name)" : ins.Name!;
			Console.WriteLine($"  [{i}] program={ins.Program} regions={ins.RegionCount} name={name}");
		}

		while (true)
		{
			Console.Write("Select instrument index: ");
			string? line = Console.ReadLine();
			if (string.IsNullOrWhiteSpace(line))
			{
				return instruments[0].Program;
			}
			if (int.TryParse(line.Trim(), out int idx) && (uint)idx < (uint)instruments.Count)
			{
				return instruments[idx].Program;
			}
			Console.WriteLine("Invalid selection.");
		}
	}

	private static void WriteWav16Stereo(string path, TimedMmlSequencer sequencer, int sampleRate, int totalFrames, float masterGain, bool softClip, double highPassHz)
	{
		if (!BitConverter.IsLittleEndian)
		{
			throw new InvalidOperationException("WAV writer requires little-endian platform.");
		}

		const short channels = 2;
		const short bitsPerSample = 16;
		int blockAlign = channels * (bitsPerSample / 8);
		int byteRate = sampleRate * blockAlign;
		int dataBytes = checked(totalFrames * blockAlign);

		using var fs = File.Create(path);
		WriteFourCC(fs, "RIFF");
		WriteU32(fs, checked((uint)(4 + (8 + 16) + (8 + dataBytes))));
		WriteFourCC(fs, "WAVE");

		WriteFourCC(fs, "fmt ");
		WriteU32(fs, 16);
		WriteU16(fs, 1); // PCM
		WriteU16(fs, (ushort)channels);
		WriteU32(fs, (uint)sampleRate);
		WriteU32(fs, (uint)byteRate);
		WriteU16(fs, (ushort)blockAlign);
		WriteU16(fs, (ushort)bitsPerSample);

		WriteFourCC(fs, "data");
		WriteU32(fs, (uint)dataBytes);

		const int chunkFrames = 2048;
		float[] fbuf = new float[chunkFrames * 2];
		short[] sbuf = new short[chunkFrames * 2];
		Span<short> sbufSpan = sbuf;

		HighPass1Pole hp = default;
		if (highPassHz > 0)
		{
			hp = HighPass1Pole.Create((float)highPassHz, sampleRate);
		}

		int remaining = totalFrames;
		while (remaining > 0)
		{
			int n = Math.Min(chunkFrames, remaining);
			Span<float> fspan = fbuf.AsSpan(0, n * 2);
			sequencer.RenderStereoInterleaved(fspan, n);
			if (highPassHz > 0)
			{
				hp.ProcessInPlaceStereoInterleaved(fspan, n);
			}
			Pcm16Converter.FloatStereoInterleavedToPcm16(fspan, sbufSpan.Slice(0, n * 2), gain: masterGain, softClip: softClip);
			ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(sbufSpan.Slice(0, n * 2));
			fs.Write(bytes);
			remaining -= n;
		}
	}

	private struct HighPass1Pole
	{
		private float _a;
		private float _prevXl;
		private float _prevYl;
		private float _prevXr;
		private float _prevYr;

		public static HighPass1Pole Create(float cutoffHz, int sampleRate)
		{
			// 1st order HPF: y[n] = a * (y[n-1] + x[n] - x[n-1])
			// a = RC / (RC + dt), RC = 1 / (2*pi*fc), dt = 1/fs
			if (cutoffHz <= 0) return default;
			float dt = 1.0f / sampleRate;
			float rc = 1.0f / (2.0f * MathF.PI * cutoffHz);
			float a = rc / (rc + dt);
			return new HighPass1Pole { _a = a };
		}

		public void ProcessInPlaceStereoInterleaved(Span<float> interleaved, int frames)
		{
			if (_a == 0) return;
			int n = frames * 2;
			for (int i = 0; i < n; i += 2)
			{
				float xl = interleaved[i];
				float yl = _a * (_prevYl + xl - _prevXl);
				_prevXl = xl;
				_prevYl = yl;
				interleaved[i] = yl;

				float xr = interleaved[i + 1];
				float yr = _a * (_prevYr + xr - _prevXr);
				_prevXr = xr;
				_prevYr = yr;
				interleaved[i + 1] = yr;
			}
		}
	}

	private static void WriteU16(Stream destination, ushort value)
	{
		Span<byte> tmp = stackalloc byte[2];
		BinaryPrimitives.WriteUInt16LittleEndian(tmp, value);
		destination.Write(tmp);
	}

	private static void WriteU32(Stream destination, uint value)
	{
		Span<byte> tmp = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32LittleEndian(tmp, value);
		destination.Write(tmp);
	}

	private static void WriteFourCC(Stream destination, FourCC id)
	{
		Span<byte> tmp = stackalloc byte[4];
		uint value = id.Value;
		MemoryMarshal.Write(tmp, in value);
		if (!BitConverter.IsLittleEndian) tmp.Reverse();
		destination.Write(tmp);
	}

	private static string[] Slice(string[] args, int start)
	{
		if (start >= args.Length) return Array.Empty<string>();
		int len = args.Length - start;
		var dst = new string[len];
		Array.Copy(args, start, dst, 0, len);
		return dst;
	}
}
