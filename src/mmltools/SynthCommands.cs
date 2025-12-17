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
			mmlArg = CliPick.PickFileFromExeDir(new[] { "*.mml", "*.txt" }, "MML", noPrompt);
			if (mmlArg is null)
			{
				Console.Error.WriteLine("MML input was omitted, and no .mml/.txt was found next to the executable.");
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

		string mmlText = mmlIsFile
			? MmlTextLoader.LoadAsCombinedMmlFromPath(mmlResolved)
			: MmlTextLoader.LoadAsCombinedMmlFromArg(mmlArg);

		byte[] bytes = File.ReadAllBytes(dlsPath);
		var dls = DlsFile.Parse(bytes, resyncOnError: true);
		DlsSoundBank bank = DlsSoundBank.Create(dls);
		byte program = PromptForInstrumentProgram(bank);

		MmlSong song = MmlParser.Parse(mmlText);
		TimedMmlSequence seq = globalTempo
			? MmlToTimedSequence.FromSong(song, MmlToTimedSequence.TempoPolicy.Global)
			: MmlToTimedSequence.FromSong(song, MmlToTimedSequence.TempoPolicy.PerTrack);

		const int sampleRate = 48_000;
		var mixer = new SynthMixer(sampleRate, maxVoices: 32);
		var sequencer = new TimedMmlSequencer(mixer, bank, seq, program);

		double renderSeconds = seconds > 0
			? seconds
			: (seq.TotalDurationSeconds > 0 ? seq.TotalDurationSeconds + 0.25 : 5.0);

		int totalFrames = checked((int)Math.Ceiling(renderSeconds * sampleRate));
		WriteWav16Stereo(outWavPath, sequencer, sampleRate, totalFrames);
		Console.WriteLine($"Wrote: {outWavPath} ({renderSeconds:F2}s, {sampleRate}Hz, stereo PCM16)");
		return 0;
	}

	private static void PrintUsage()
	{
		Console.Error.WriteLine("Usage:");
		Console.Error.WriteLine("  mml-tools synth render [path-to-dls] [mml-or-mml.txt] [out.wav] [seconds] [--track-tempo] [--no-prompt]");
		Console.Error.WriteLine();
		Console.Error.WriteLine("Notes:");
		Console.Error.WriteLine("  - if out.wav is omitted, it defaults to out/<input>.wav (only when input is a file).");
		Console.Error.WriteLine("  - if DLS/MML args are omitted, scans the executable directory and prompts you to pick.");
		Console.Error.WriteLine("  - --no-prompt: skip prompts and select the first match.");
		Console.Error.WriteLine("  - default: global tempo (3MLE-style). Use --track-tempo for legacy per-channel tempo.");
	}

	private static byte PromptForInstrumentProgram(DlsSoundBank bank)
	{
		var instruments = bank.GetInstruments();
		if (instruments.Count == 0)
		{
			return 0;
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

	private static void WriteWav16Stereo(string path, TimedMmlSequencer sequencer, int sampleRate, int totalFrames)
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

		int remaining = totalFrames;
		while (remaining > 0)
		{
			int n = Math.Min(chunkFrames, remaining);
			Span<float> fspan = fbuf.AsSpan(0, n * 2);
			sequencer.RenderStereoInterleaved(fspan, n);
			Pcm16Converter.FloatStereoInterleavedToPcm16(fspan, sbufSpan.Slice(0, n * 2));
			ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(sbufSpan.Slice(0, n * 2));
			fs.Write(bytes);
			remaining -= n;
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
