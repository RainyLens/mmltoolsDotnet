using System;
using System.IO;
using System.IO.Compression;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Diagnosers;
using mml;
using mmltools.benchmarks;

// NOTE:
// - Benchmarks should avoid file I/O inside [Benchmark] methods.
// - Use [GlobalSetup] for loading assets and building reusable structures.

[MemoryDiagnoser]
public class DlsParseBenchmarks
{
	private byte[] _dlsBytes = null!;

	[GlobalSetup]
	public void Setup()
	{
		string path = BenchmarkAssets.FindFile("MSXspirit01.dls");
		_dlsBytes = File.ReadAllBytes(path);
	}

	[Benchmark]
	public DlsFile ParseResyncOn()
		=> DlsFile.Parse(_dlsBytes, resyncOnError: true);

	[Benchmark]
	public DlsFile ParseResyncOff()
		=> DlsFile.Parse(_dlsBytes, resyncOnError: false);
}

[MemoryDiagnoser]
public class DlsSoundBankBenchmarks
{
	private DlsFile _dls = null!;

	[GlobalSetup]
	public void Setup()
	{
		string path = BenchmarkAssets.FindFile("MSXspirit01.dls");
		byte[] bytes = File.ReadAllBytes(path);
		_dls = DlsFile.Parse(bytes, resyncOnError: true);
	}

	[Benchmark]
	public DlsSoundBank CreateBank()
		=> DlsSoundBank.Create(_dls);
}

[MemoryDiagnoser]
public class MmlParseBenchmarks
{
	// NOTE: Too-small inputs often get dominated by JIT/overheads.
	// Keep at least a few thousand notes to get stable measurements.
	[Params(2048, 8192)]
	public int NotesPerChannel;

	private string _combined = string.Empty;

	[GlobalSetup]
	public void Setup()
	{
		string ch1 = BuildChannel(NotesPerChannel, octave: 5);
		string ch2 = BuildChannel(NotesPerChannel, octave: 4);
		string ch3 = BuildChannel(NotesPerChannel, octave: 3);
		_combined = $"{ch1},{ch2},{ch3};";
	}

	[Benchmark]
	public MmlSong ParseCombined()
		=> MmlParser.Parse(_combined);

	[Benchmark]
	public TimedMmlSequence ParseAndSequence_GlobalTempo()
	{
		MmlSong song = MmlParser.Parse(_combined);
		return MmlToTimedSequence.FromSong(song, MmlToTimedSequence.TempoPolicy.Global);
	}

	private static string BuildChannel(int notes, int octave)
	{
		// Deterministic, no randomness.
		// More "realistic" than a pure scale: include octave shifts, ties, rests, tempo changes.
		var sb = new System.Text.StringBuilder(notes * 4 + 128);
		sb.Append("T120 ");
		sb.Append('O');
		sb.Append(octave);
		sb.Append(" L16 V12 ");

		ReadOnlySpan<char> scale = "CDEFGAB";
		for (int i = 0; i < notes; i++)
		{
			// Every ~bar: tempo nudge + octave motion.
			if ((i % 128) == 0 && i != 0)
			{
				int t = 100 + ((i / 128) % 5) * 10;
				sb.Append(" T");
				sb.Append(t);
				sb.Append(' ');
			}
			if ((i % 64) == 0 && i != 0)
			{
				sb.Append(((i / 64) % 2) == 0 ? '<' : '>');
			}

			char n = scale[i % scale.Length];
			sb.Append(n);

			// Add a tie occasionally.
			if ((i % 31) == 0) sb.Append('&').Append(n);

			// Add short rests occasionally.
			if ((i % 17) == 0) sb.Append('R');

			if ((i % 16) == 15) sb.Append(' ');
		}
		return sb.ToString();
	}
}

[MemoryDiagnoser]
public class ZipPackageLoaderBenchmarks
{
	[Params(1, 3, 5)]
	public int Parts;

	private byte[] _zipBytes = null!;

	[GlobalSetup]
	public void Setup()
	{
		_zipBytes = CreateZipBytes(Parts);
	}

	[Benchmark]
	public MmlPackageLoadResult LoadFromZipStream()
	{
		using var ms = new MemoryStream(_zipBytes, writable: false);
		return MmlZipPackageLoader.LoadFromZipStream(ms, sourceNameForErrors: "in-memory.zip");
	}

	private static byte[] CreateZipBytes(int parts)
	{
		using var ms = new MemoryStream();
		using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
		{
			for (int i = 0; i < parts; i++)
			{
				var e = zip.CreateEntry($"piano{i + 1}.txt");
				using var w = new StreamWriter(e.Open());
				w.Write("MML@T120 O5 L16 CDEFGAB, T120 O4 L16 CDEFGAB, T120 O3 L16 CDEFGAB;");
			}
		}
		return ms.ToArray();
	}
}

[MemoryDiagnoser]
public class LocalTest2ZipBenchmarks
{
	private byte[] _zipBytes = null!;

	[GlobalSetup]
	public void Setup()
	{
		// Prefer a local sample zip (ignored by git): samples/test2.zip
		// If it doesn't exist (e.g., CI), fall back to a generated zip with strict MML@ content.
		string? path = BenchmarkAssets.FindOptionalFile(Path.Combine("samples", "test2.zip"));
		if (path is not null)
		{
			_zipBytes = File.ReadAllBytes(path);
			return;
		}

		_zipBytes = CreateFallbackZipBytes(parts: 3);
	}

	[Benchmark]
	public MmlPackageLoadResult Load_test2_or_fallback()
	{
		using var ms = new MemoryStream(_zipBytes, writable: false);
		return MmlZipPackageLoader.LoadFromZipStream(ms, sourceNameForErrors: "test2.zip (local or fallback)");
	}

	private static byte[] CreateFallbackZipBytes(int parts)
	{
		using var ms = new MemoryStream();
		using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
		{
			for (int i = 0; i < parts; i++)
			{
				var e = zip.CreateEntry($"piano{i + 1}.txt");
				using var w = new StreamWriter(e.Open());
				w.Write("MML@T120 O5 L16 CDEFGAB CDEFGAB CDEFGAB, T120 O4 L16 CDEFGAB CDEFGAB CDEFGAB, T120 O3 L16 CDEFGAB CDEFGAB CDEFGAB;");
			}
		}
		return ms.ToArray();
	}
}

[MemoryDiagnoser]
public class Large3MleZipPackageLoaderBenchmarks
{
	[Params(1, 3)]
	public int Parts;

	[Params(4096, 16384)]
	public int NotesPerChannel;

	private byte[] _zipBytes = null!;

	[GlobalSetup]
	public void Setup()
	{
		_zipBytes = CreateZipBytes(parts: Parts, notesPerChannel: NotesPerChannel);
	}

	[Benchmark]
	public MmlPackageLoadResult Load3MleZip()
	{
		using var ms = new MemoryStream(_zipBytes, writable: false);
		return MmlZipPackageLoader.LoadFromZipStream(ms, sourceNameForErrors: "3mle-in-memory.zip");
	}

	private static byte[] CreateZipBytes(int parts, int notesPerChannel)
	{
		using var ms = new MemoryStream();
		using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
		{
			for (int i = 0; i < parts; i++)
			{
				var e = zip.CreateEntry($"part{i + 1}.txt");
				using var w = new StreamWriter(e.Open());
				w.Write(Generate3MleText(notesPerChannel));
			}
		}
		return ms.ToArray();
	}

	private static string Generate3MleText(int notesPerChannel)
	{
		// "Realistic" 3MLE-ish wrapper to stress the loader.
		// (We intentionally avoid committing any real-world copyrighted score.)
		string ch1 = GenerateMmlChannel(notesPerChannel, baseOctave: 5);
		string ch2 = GenerateMmlChannel(notesPerChannel, baseOctave: 4);
		string ch3 = GenerateMmlChannel(notesPerChannel, baseOctave: 3);

		return "[Settings]\n"
			+ "Encoding=utf-8\n"
			+ "Title=BENCH\n"
			+ "\n[Channel1]\n" + ch1 + "\n"
			+ "[Channel2]\n" + ch2 + "\n"
			+ "[Channel3]\n" + ch3 + "\n"
			+ "\n[3MLE EXTENSION]\n"
			+ "/* DO NOT EDIT!! */\n"
			+ "c=0\n";
	}

	private static string GenerateMmlChannel(int notes, int baseOctave)
	{
		var sb = new System.Text.StringBuilder(notes * 4 + 64);
		sb.Append("T120 ");
		sb.Append('O').Append(baseOctave).Append(" L16 V15 ");
		ReadOnlySpan<char> scale = "CDEFGAB";
		for (int i = 0; i < notes; i++)
		{
			if ((i % 256) == 0 && i != 0) sb.Append(" T140 ");
			if ((i % 128) == 0 && i != 0) sb.Append(((i / 128) % 2) == 0 ? '<' : '>');
			char n = scale[(i + baseOctave) % scale.Length];
			sb.Append(n);
			if ((i % 23) == 0) sb.Append('&').Append(n);
			if ((i % 19) == 0) sb.Append('R');
			if ((i % 16) == 15) sb.Append(' ');
		}
		return sb.ToString();
	}
}

[MemoryDiagnoser]
public class SynthRenderBenchmarks
{
	// Typical song lengths to sanity-check: ~1:30, 3:00, 5:00
	[Params(1, 3, 10, 90, 180, 300)]
	public int Seconds;

	private DlsSoundBank _bank = null!;
	private TimedMmlSequence _seq = null!;
	private bool _statsEnabled;
	private MixStats _lastPartStats;
	private MixStats _lastEnsembleStats;

	[GlobalSetup]
	public void Setup()
	{
		_statsEnabled = BenchOptions.EnableStats;
		_lastPartStats = default;
		_lastEnsembleStats = default;

		// Asset is copied to output dir by the csproj.
		string dlsPath = BenchmarkAssets.FindFile("MSXspirit01.dls");
		byte[] dlsBytes = File.ReadAllBytes(dlsPath);
		var dls = DlsFile.Parse(dlsBytes, resyncOnError: true);
		_bank = DlsSoundBank.Create(dls);

		// Create a long-enough combined MML so the sequencer has plenty to do.
		string ch1 = BuildRenderChannel(notes: 16000, octave: 5);
		string ch2 = BuildRenderChannel(notes: 14000, octave: 4);
		string ch3 = BuildRenderChannel(notes: 12000, octave: 3);
		string combined = $"{ch1},{ch2},{ch3};";

		MmlSong song = MmlParser.Parse(combined);
		_seq = MmlToTimedSequence.FromSong(song, MmlToTimedSequence.TempoPolicy.Global);
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		if (!_statsEnabled) return;
		// Use stdout so it shows up in BenchmarkDotNet's captured output reliably.
		Console.WriteLine($"[stats] Seconds={Seconds} EnsembleMax={_lastEnsembleStats.MaxActiveVoices} EnsembleAvg={_lastEnsembleStats.AvgActiveVoices:F2} EnsembleBlocks={_lastEnsembleStats.MixBlocks} | PartMax={_lastPartStats.MaxActiveVoices} PartAvg={_lastPartStats.AvgActiveVoices:F2} PartMixCalls={_lastPartStats.MixBlocks}");
	}

	[Benchmark]
	public int RenderStereoToFloatBuffer()
	{
		const int sampleRate = 48_000;
		int frames = checked(Seconds * sampleRate);
		var mixer = new SynthMixer(sampleRate, maxVoices: 128);
		var sequencer = new TimedMmlSequencer(mixer, _bank, _seq, program: 0);

		// Render in chunks to mimic real writer behavior and avoid huge single-span operations.
		const int chunkFrames = 2048;
		float[] buf = new float[chunkFrames * 2];
		int remaining = frames;
		int checksum = 0;
		MixStats partStats = default;
		MixStats ensembleStats = default;
		while (remaining > 0)
		{
			int n = Math.Min(chunkFrames, remaining);
			Span<float> span = buf.AsSpan(0, n * 2);
			if (_statsEnabled)
			{
				// Chunk-level active voices (more intuitive for "how many voices are playing")
				ensembleStats.AddBlock(n, mixer.CountActiveVoices());
				sequencer.RenderStereoInterleaved(span, n, ref partStats);
			}
			else
			{
				sequencer.RenderStereoInterleaved(span, n);
			}

			// Prevent the JIT from (theoretically) dead-code-eliminating the render path.
			// (Using a tiny integer checksum is cheap vs. the render work.)
			checksum ^= BitConverter.SingleToInt32Bits(buf[0]);
			remaining -= n;
		}
		_lastPartStats = partStats;
		_lastEnsembleStats = ensembleStats;
		return checksum;
	}

	private static string BuildRenderChannel(int notes, int octave)
	{
		// Keep it "musical" enough: tempo changes, octave motion, occasional rests.
		var sb = new System.Text.StringBuilder(notes * 4 + 256);
		sb.Append("T120 ");
		sb.Append('O').Append(octave).Append(" L8 V12 ");
		ReadOnlySpan<char> scale = "CDEFGAB";
		for (int i = 0; i < notes; i++)
		{
			if ((i % 512) == 0 && i != 0)
			{
				int t = 90 + ((i / 512) % 8) * 5;
				sb.Append(" T").Append(t).Append(' ');
			}
			if ((i % 256) == 0 && i != 0) sb.Append(((i / 256) % 2) == 0 ? '<' : '>');

			char n = scale[i % scale.Length];
			sb.Append(n);
			if ((i % 29) == 0) sb.Append('&').Append(n);
			if ((i % 37) == 0) sb.Append('R');
			if ((i % 16) == 15) sb.Append(' ');
		}
		return sb.ToString();
	}
}
