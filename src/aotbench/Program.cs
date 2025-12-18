using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using mml;

// NativeAOT-friendly micro-harness.
// Motivation: BenchmarkDotNet 0.14.0 supports NativeAOT up to nativeaot90 monikers,
// while this repo targets net10.0. This harness lets us still measure NativeAOT performance
// for net10 by doing "dotnet publish /p:PublishAot=true" and timing the render loop.

int[] seconds = new[] { 90, 180, 300 };
int warmup = 5;
int iterations = 30;
string measure = "engine"; // engine | wav-null | wav-file
int parts = 1;
int voicesPerPart = 32;
bool statsEnabled = false;

foreach (string arg in args)
{
	if (arg.StartsWith("--seconds=", StringComparison.OrdinalIgnoreCase))
	{
		string list = arg.Substring("--seconds=".Length);
		seconds = list
			.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(s => int.Parse(s, CultureInfo.InvariantCulture))
			.ToArray();
	}
	else if (arg.StartsWith("--measure=", StringComparison.OrdinalIgnoreCase))
	{
		measure = arg.Substring("--measure=".Length).Trim();
	}
	else if (arg.StartsWith("--parts=", StringComparison.OrdinalIgnoreCase))
	{
		parts = int.Parse(arg.Substring("--parts=".Length), CultureInfo.InvariantCulture);
	}
	else if (arg.StartsWith("--voices-per-part=", StringComparison.OrdinalIgnoreCase))
	{
		voicesPerPart = int.Parse(arg.Substring("--voices-per-part=".Length), CultureInfo.InvariantCulture);
	}
	else if (arg.Equals("--stats", StringComparison.OrdinalIgnoreCase))
	{
		statsEnabled = true;
	}
	else if (arg.StartsWith("--warmup=", StringComparison.OrdinalIgnoreCase))
	{
		warmup = int.Parse(arg.Substring("--warmup=".Length), CultureInfo.InvariantCulture);
	}
	else if (arg.StartsWith("--iterations=", StringComparison.OrdinalIgnoreCase))
	{
		iterations = int.Parse(arg.Substring("--iterations=".Length), CultureInfo.InvariantCulture);
	}
}

if (parts <= 0) parts = 1;
if (parts > 128) parts = 128;
if (voicesPerPart <= 0) voicesPerPart = 1;
if (voicesPerPart > 512) voicesPerPart = 512;

Console.WriteLine("mmltools AOT harness");
Console.WriteLine($"  BaseDir     : {AppContext.BaseDirectory}");
Console.WriteLine($"  Framework   : {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
Console.WriteLine($"  OS          : {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
Console.WriteLine($"  Processor   : {Environment.ProcessorCount} logical");
Console.WriteLine($"  Seconds     : {string.Join(",", seconds)}");
Console.WriteLine($"  Parts       : {parts} (each part = 3 channels)");
Console.WriteLine($"  Voices/Part  : {voicesPerPart}");
Console.WriteLine($"  Stats       : {(statsEnabled ? "on" : "off")}");
Console.WriteLine($"  Warmup      : {warmup}");
Console.WriteLine($"  Iterations  : {iterations}\n");
Console.WriteLine($"  Measure     : {measure} (engine | wav-null | wav-file)\n");

// One-time setup (kept out of timed region, similar to BenchmarkDotNet [GlobalSetup]).
var setup = CreateSharedSetup(parts, seconds.Max());

Console.WriteLine("Seconds, Mean(ms), StdDev(ms), Min(ms), P50(ms), P95(ms), Max(ms), RealtimeFactor(x), ChecksumXor");
foreach (int s in seconds)
{
	(int checksumXor, double[] samplesMs, MixStats? runStats) = MeasureRender(setup, seconds: s, warmup: warmup, iterations: iterations, measure: measure, parts: parts, voicesPerPart: voicesPerPart, statsEnabled: statsEnabled);

	Stats st = Stats.From(samplesMs);
	double meanSeconds = st.Mean / 1000.0;
	double rtf = s / meanSeconds;

	if (statsEnabled && runStats.HasValue)
	{
		// Note: This is per-mixer-call stats (i.e., per part). For ensemble-wide polyphony,
		// use the EnsembleStats printed below.
		MixStats part = runStats.Value;
		Console.WriteLine(
			$"{s}, {st.Mean:F3}, {st.StdDev:F3}, {st.Min:F3}, {st.P50:F3}, {st.P95:F3}, {st.Max:F3}, {rtf:F0}, 0x{checksumXor:X8}, PartMax={part.MaxActiveVoices}, PartAvg={part.AvgActiveVoices:F2}, PartMixCalls={part.MixBlocks}");
	}
	else
	{
		Console.WriteLine(
			$"{s}, {st.Mean:F3}, {st.StdDev:F3}, {st.Min:F3}, {st.P50:F3}, {st.P95:F3}, {st.Max:F3}, {rtf:F0}, 0x{checksumXor:X8}");
	}
}

static SharedSetup CreateSharedSetup(int parts, int maxSeconds)
{
	string dlsPath = BenchmarkAssets.FindFile("MSXspirit01.dls");
	byte[] dlsBytes = File.ReadAllBytes(dlsPath);
	var dls = DlsFile.Parse(dlsBytes, resyncOnError: true);
	DlsSoundBank bank = DlsSoundBank.Create(dls);

	// Choose up to N distinct programs from the DLS to better approximate a multi-instrument ensemble.
	// If the DLS exposes fewer instruments, wrap around deterministically.
	var instruments = bank.GetInstruments();
	if (instruments.Count == 0)
	{
		// Fallback: still allow benchmarking; the bank will fallback to first instrument internally.
		instruments = new[] { new DlsSoundBank.InstrumentInfo(0, 0, null) };
	}

	var partTemplates = new PartTemplate[parts];
	for (int p = 0; p < parts; p++)
	{
		byte program = instruments[p % instruments.Count].Program;

		// Build a 3-channel score per part. Ensure strings are separately allocated per part.
		string ch1 = BuildRenderChannel(seconds: maxSeconds, octave: 5 - (p % 3), seed: p * 31 + 1);
		string ch2 = BuildRenderChannel(seconds: maxSeconds, octave: 4 - (p % 3), seed: p * 31 + 2);
		string ch3 = BuildRenderChannel(seconds: maxSeconds, octave: 3 - (p % 3), seed: p * 31 + 3);
		string combined = $"{ch1},{ch2},{ch3};";

		// Force a fresh allocation (avoid any chance of sharing/aliasing affecting cache patterns).
		combined = new string(combined.ToCharArray());

		MmlSong song = MmlParser.Parse(combined);
		TimedMmlSequence seq = MmlToTimedSequence.FromSong(song, MmlToTimedSequence.TempoPolicy.Global);
		partTemplates[p] = new PartTemplate(program, seq);
	}

	return new SharedSetup(bank, partTemplates);
}

static (int checksumXor, double[] samplesMs, MixStats? runPartStats) MeasureRender(SharedSetup setup, int seconds, int warmup, int iterations, string measure, int parts, int voicesPerPart, bool statsEnabled)
{
	Func<SharedSetup, int, int, int, bool, WorkResult> work = measure.ToLowerInvariant() switch
	{
		"engine" => RenderStereoToFloatBuffer,
		"wav-null" => static (s, sec, p, vpp, se) => RenderWavPcm16StereoToStream(s, sec, Stream.Null, p, vpp, se),
		"wav-file" => static (s, sec, p, vpp, se) => RenderWavPcm16StereoToTempFile(s, sec, p, vpp, se),
		_ => throw new ArgumentException($"Unknown --measure: '{measure}'. Expected engine|wav-null|wav-file.")
	};

	// Warmup
	for (int i = 0; i < warmup; i++)
	{
		_ = work(setup, seconds, parts, voicesPerPart, false);
	}

	double[] samples = new double[iterations];
	int checksumXor = 0;
	MixStats? runPartStats = null;
	MixStats? runEnsembleStats = null;
	for (int i = 0; i < iterations; i++)
	{
		var sw = Stopwatch.StartNew();
		WorkResult wr = work(setup, seconds, parts, voicesPerPart, statsEnabled);
		sw.Stop();

		samples[i] = sw.Elapsed.TotalMilliseconds;
		checksumXor ^= wr.Checksum;
		if (statsEnabled && runPartStats is null)
		{
			runPartStats = wr.PartStats;
			runEnsembleStats = wr.EnsembleStats;
		}
	}

	if (statsEnabled && runEnsembleStats.HasValue)
	{
		MixStats ens = runEnsembleStats.Value;
		Console.WriteLine($"  [stats] EnsembleMax={ens.MaxActiveVoices} EnsembleAvg={ens.AvgActiveVoices:F2} EnsembleBlocks={ens.MixBlocks} (chunk-level total active voices)");
	}

	return (checksumXor, samples, runPartStats);
}

static WorkResult RenderStereoToFloatBuffer(SharedSetup setup, int seconds, int parts, int voicesPerPart, bool statsEnabled)
{
	const int sampleRate = 48_000;
	int frames = checked(seconds * sampleRate);

	(SynthMixer Mixer, TimedMmlSequencer Sequencer)[] runtimes = CreateRuntimes(setup, sampleRate, parts, voicesPerPart);

	const int chunkFrames = 2048;
	float[] buf = new float[chunkFrames * 2];
	int remaining = frames;
	int checksum = 0;
	MixStats partStats = default;
	MixStats ensembleStats = default;
	while (remaining > 0)
	{
		int n = Math.Min(chunkFrames, remaining);
		Span<float> fspan = buf.AsSpan(0, n * 2);
		fspan.Clear();

		if (statsEnabled)
		{
			int totalActive = 0;
			for (int i = 0; i < runtimes.Length; i++) totalActive += runtimes[i].Mixer.CountActiveVoices();
			ensembleStats.AddBlock(n, totalActive);
		}

		for (int i = 0; i < runtimes.Length; i++)
		{
			if (statsEnabled) runtimes[i].Sequencer.RenderStereoInterleavedAdd(fspan, n, ref partStats);
			else runtimes[i].Sequencer.RenderStereoInterleavedAdd(fspan, n);
		}
		checksum ^= BitConverter.SingleToInt32Bits(buf[0]);
		remaining -= n;
	}
	return new WorkResult(checksum, partStats, ensembleStats);
}

static WorkResult RenderWavPcm16StereoToTempFile(SharedSetup setup, int seconds, int parts, int voicesPerPart, bool statsEnabled)
{
	string tmpPath = Path.Combine(Path.GetTempPath(), $"mmltools-aotbench-{Environment.ProcessId}-{Guid.NewGuid():N}.wav");
	try
	{
		using var fs = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 64 * 1024);
		return RenderWavPcm16StereoToStream(setup, seconds, fs, parts, voicesPerPart, statsEnabled);
	}
	finally
	{
		try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
	}
}

static WorkResult RenderWavPcm16StereoToStream(SharedSetup setup, int seconds, Stream destination, int parts, int voicesPerPart, bool statsEnabled)
{
	if (!BitConverter.IsLittleEndian)
	{
		throw new InvalidOperationException("WAV writer requires little-endian platform.");
	}

	const int sampleRate = 48_000;
	const short channels = 2;
	const short bitsPerSample = 16;
	int frames = checked(seconds * sampleRate);
	int blockAlign = channels * (bitsPerSample / 8);
	int byteRate = sampleRate * blockAlign;
	int dataBytes = checked(frames * blockAlign);

	(SynthMixer Mixer, TimedMmlSequencer Sequencer)[] runtimes = CreateRuntimes(setup, sampleRate, parts, voicesPerPart);

	// RIFF header
	WriteFourCC(destination, "RIFF");
	WriteU32(destination, checked((uint)(4 + (8 + 16) + (8 + dataBytes))));
	WriteFourCC(destination, "WAVE");

	WriteFourCC(destination, "fmt ");
	WriteU32(destination, 16);
	WriteU16(destination, 1); // PCM
	WriteU16(destination, (ushort)channels);
	WriteU32(destination, (uint)sampleRate);
	WriteU32(destination, (uint)byteRate);
	WriteU16(destination, (ushort)blockAlign);
	WriteU16(destination, (ushort)bitsPerSample);

	WriteFourCC(destination, "data");
	WriteU32(destination, (uint)dataBytes);

	// Payload
	const int chunkFrames = 2048;
	float[] fbuf = new float[chunkFrames * 2];
	short[] sbuf = new short[chunkFrames * 2];
	Span<short> sbufSpan = sbuf;

	int remaining = frames;
	int checksum = 0;
	MixStats partStats = default;
	MixStats ensembleStats = default;
	while (remaining > 0)
	{
		int n = Math.Min(chunkFrames, remaining);
		Span<float> fspan = fbuf.AsSpan(0, n * 2);
		fspan.Clear();

		if (statsEnabled)
		{
			int totalActive = 0;
			for (int i = 0; i < runtimes.Length; i++) totalActive += runtimes[i].Mixer.CountActiveVoices();
			ensembleStats.AddBlock(n, totalActive);
		}

		for (int i = 0; i < runtimes.Length; i++)
		{
			if (statsEnabled) runtimes[i].Sequencer.RenderStereoInterleavedAdd(fspan, n, ref partStats);
			else runtimes[i].Sequencer.RenderStereoInterleavedAdd(fspan, n);
		}
		Pcm16Converter.FloatStereoInterleavedToPcm16(fspan, sbufSpan.Slice(0, n * 2), gain: 1.0f, softClip: false);
		ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(sbufSpan.Slice(0, n * 2));
		destination.Write(bytes);
		checksum ^= BitConverter.SingleToInt32Bits(fspan[0]);
		remaining -= n;
	}

	return new WorkResult(checksum, partStats, ensembleStats);
}

static (SynthMixer Mixer, TimedMmlSequencer Sequencer)[] CreateRuntimes(SharedSetup setup, int sampleRate, int parts, int voicesPerPart)
{
	int n = Math.Min(parts, setup.Parts.Length);
	var runtimes = new (SynthMixer Mixer, TimedMmlSequencer Sequencer)[n];
	for (int i = 0; i < n; i++)
	{
		var mixer = new SynthMixer(sampleRate, maxVoices: voicesPerPart);
		runtimes[i] = (mixer, new TimedMmlSequencer(mixer, setup.Bank, setup.Parts[i].Sequence, program: setup.Parts[i].Program));
	}
	return runtimes;
}

static void WriteU16(Stream destination, ushort value)
{
	Span<byte> tmp = stackalloc byte[2];
	BinaryPrimitives.WriteUInt16LittleEndian(tmp, value);
	destination.Write(tmp);
}

static void WriteU32(Stream destination, uint value)
{
	Span<byte> tmp = stackalloc byte[4];
	BinaryPrimitives.WriteUInt32LittleEndian(tmp, value);
	destination.Write(tmp);
}

static void WriteFourCC(Stream destination, string id)
{
	if (id is null || id.Length != 4)
	{
		throw new ArgumentOutOfRangeException(nameof(id), "FourCC must be exactly 4 characters.");
	}
	Span<byte> tmp = stackalloc byte[4];
	tmp[0] = (byte)id[0];
	tmp[1] = (byte)id[1];
	tmp[2] = (byte)id[2];
	tmp[3] = (byte)id[3];
	destination.Write(tmp);
}

static string BuildRenderChannel(int seconds, int octave, int seed)
{
	// Roughly fill the requested duration with 8th notes at T120.
	// L8 => 0.5 beats; at 120 bpm => 0.25 sec per note.
	int notes = Math.Max(1, seconds * 4 + 64); // +margin so it doesn't run out
	var sb = new System.Text.StringBuilder(notes * 4 + 256);
	sb.Append("T120 ");
	sb.Append('O').Append(octave).Append(" L8 V12 ");
	ReadOnlySpan<char> scale = "CDEFGAB";
	int phase = seed;
	for (int i = 0; i < notes; i++)
	{
		if ((i % 512) == 0 && i != 0)
		{
			int t = 90 + ((i / 512) % 8) * 5;
			sb.Append(" T").Append(t).Append(' ');
		}
		if ((i % 256) == 0 && i != 0) sb.Append(((i / 256) % 2) == 0 ? '<' : '>');

		// Simple deterministic variation per part/channel so patterns diverge.
		phase = unchecked(phase * 1103515245 + 12345);
		int idx = (i + (phase >> 16)) % scale.Length;
		if (idx < 0) idx += scale.Length;
		char n = scale[idx];
		sb.Append(n);
		if ((i % 29) == 0) sb.Append('&').Append(n);
		if ((i % 37) == 0) sb.Append('R');
		if ((i % 16) == 15) sb.Append(' ');
	}
	return sb.ToString();
}

readonly record struct PartTemplate(byte Program, TimedMmlSequence Sequence);

readonly record struct SharedSetup(DlsSoundBank Bank, PartTemplate[] Parts);

readonly record struct Stats(double Mean, double StdDev, double Min, double P50, double P95, double Max)
{
	public static Stats From(IReadOnlyList<double> samples)
	{
		double min = double.PositiveInfinity;
		double max = double.NegativeInfinity;
		double sum = 0;
		for (int i = 0; i < samples.Count; i++)
		{
			double x = samples[i];
			sum += x;
			if (x < min) min = x;
			if (x > max) max = x;
		}

		double mean = sum / samples.Count;
		double var = 0;
		for (int i = 0; i < samples.Count; i++)
		{
			double d = samples[i] - mean;
			var += d * d;
		}
		var /= samples.Count; // population variance
		double stddev = Math.Sqrt(var);

		// percentiles
		double[] sorted = samples.ToArray();
		Array.Sort(sorted);
		double p50 = Percentile(sorted, 0.50);
		double p95 = Percentile(sorted, 0.95);

		return new Stats(mean, stddev, min, p50, p95, max);
	}

	private static double Percentile(double[] sorted, double p)
	{
		if (sorted.Length == 0) return double.NaN;
		if (sorted.Length == 1) return sorted[0];

		double idx = (sorted.Length - 1) * p;
		int lo = (int)Math.Floor(idx);
		int hi = (int)Math.Ceiling(idx);
		if (lo == hi) return sorted[lo];
		double t = idx - lo;
		return sorted[lo] * (1 - t) + sorted[hi] * t;
	}
}
