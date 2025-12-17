using System;
using System.IO;
using System.Text;

internal static class DlsCommands
{
	public static int Run(string[] args)
	{
		if (args.Length > 4)
		{
			PrintUsage();
			return 2;
		}

		bool noPrompt = false;
		var rest = new System.Collections.Generic.List<string>();
		for (int i = 0; i < args.Length; i++)
		{
			string a = args[i];
			if (a.Equals("--no-prompt", StringComparison.OrdinalIgnoreCase))
			{
				noPrompt = true;
				continue;
			}
			rest.Add(a);
		}

		string mode = "instruments";
		string? path = null;
		string? outputDir = null;

		if (rest.Count > 0 && rest[0] is ("instruments" or "dump" or "extract-waves" or "report-waves"))
		{
			mode = rest[0];
			if (rest.Count > 1) path = rest[1];
			if (rest.Count > 2) outputDir = rest[2];
		}
		else
		{
			if (rest.Count > 0) path = rest[0];
			if (rest.Count > 1) outputDir = rest[1];
		}

		if (mode is not ("instruments" or "dump" or "extract-waves" or "report-waves"))
		{
			PrintUsage();
			return 2;
		}
		if (mode == "report-waves" && outputDir is not null)
		{
			PrintUsage();
			return 2;
		}
		if (mode != "extract-waves" && outputDir is not null)
		{
			PrintUsage();
			return 2;
		}

		if (path is null)
		{
			path = CliPick.PickFileFromExeDir(new[] { "*.dls" }, "DLS", noPrompt);
			if (path is null)
			{
				Console.Error.WriteLine("DLS file was omitted, and no .dls was found next to the executable.");
				return 2;
			}
		}

		path = CliPath.ResolveExistingFile(path);
		if (mode == "extract-waves" && outputDir is null)
		{
			outputDir = CliPath.DefaultOutDirForExtractWaves(path);
		}

		if (!File.Exists(path))
		{
			Console.Error.WriteLine("File not found.");
			return 2;
		}

		byte[] bytes = File.ReadAllBytes(path);

		if (mode == "dump")
		{
			DumpRiffTree(bytes);
			return 0;
		}
		if (mode == "extract-waves")
		{
			return ExtractWaves(bytes, outputDir!);
		}
		if (mode == "report-waves")
		{
			ReportWaves(bytes);
			return 0;
		}

		DumpInstrumentList(bytes);
		return 0;
	}

	private static void PrintUsage()
	{
		Console.Error.WriteLine("Usage:");
		Console.Error.WriteLine("  mml-tools dls <path-to-dls-file>");
		Console.Error.WriteLine("  mml-tools dls instruments <path-to-dls-file>");
		Console.Error.WriteLine("  mml-tools dls dump <path-to-dls-file>");
		Console.Error.WriteLine("  mml-tools dls extract-waves <path-to-dls-file> <output-dir>");
		Console.Error.WriteLine("  mml-tools dls report-waves <path-to-dls-file>");
	}

	private static int ExtractWaves(ReadOnlyMemory<byte> bytes, string outputDir)
	{
		Directory.CreateDirectory(outputDir);

		var dls = DlsFile.Parse(bytes, resyncOnError: true);
		if (!DlsWavePool.TryGetWavePool(dls, out var wvpl))
		{
			Console.Error.WriteLine("DLS has no wave pool (LIST(wvpl)).");
			return 2;
		}

		int ok = 0;
		int fail = 0;
		int index = 0;
		foreach (var wave in DlsWavePool.EnumerateWaves(wvpl))
		{
			string fileName = $"wave_{index:D4}.wav";
			string outPath = Path.Combine(outputDir, fileName);

			try
			{
				bool written;
				using (var fs = File.Create(outPath))
				{
					written = DlsWaveWriter.TryWriteWaveFile(wave, fs);
				}

				if (!written)
				{
					fail++;
					File.Delete(outPath);
				}
				else
				{
					ok++;
				}
			}
			catch
			{
				fail++;
				try { if (File.Exists(outPath)) File.Delete(outPath); } catch { }
			}

			index++;
		}

		Console.WriteLine($"Exported WAV files: ok={ok}, failed={fail}, dir={outputDir}");
		return fail == 0 ? 0 : 1;
	}

	private static void ReportWaves(ReadOnlyMemory<byte> bytes)
	{
		var dls = DlsFile.Parse(bytes, resyncOnError: true);
		if (!DlsWavePool.TryGetWavePool(dls, out var wvpl))
		{
			Console.Error.WriteLine("DLS has no wave pool (LIST(wvpl)).");
			return;
		}

		int total = 0;
		int withFmt = 0;
		int withData = 0;
		int pcm = 0;
		long totalDataBytes = 0;
		double totalSeconds = 0;

		var byFormatTag = new System.Collections.Generic.Dictionary<ushort, int>();
		var bySampleRate = new System.Collections.Generic.Dictionary<uint, int>();
		var byChannels = new System.Collections.Generic.Dictionary<ushort, int>();
		var byBps = new System.Collections.Generic.Dictionary<ushort, int>();

		foreach (var wave in DlsWavePool.EnumerateWaves(wvpl))
		{
			total++;

			bool hasFmt = DlsWave.TryGetFormat(wave, out var fmt);
			bool hasDataLen = DlsWave.TryGetDataLength(wave, out int dataBytes);

			if (hasFmt)
			{
				withFmt++;
				Increment(byFormatTag, fmt.FormatTag);
				Increment(bySampleRate, fmt.SamplesPerSec);
				Increment(byChannels, fmt.Channels);
				Increment(byBps, fmt.BitsPerSample);
				if (fmt.FormatTag == 1) pcm++;
			}
			if (hasDataLen)
			{
				withData++;
				totalDataBytes += dataBytes;
			}
			if (hasFmt && hasDataLen && fmt.AvgBytesPerSec != 0)
			{
				totalSeconds += dataBytes / (double)fmt.AvgBytesPerSec;
			}
		}

		double totalMiB = totalDataBytes / (1024.0 * 1024.0);
		Console.WriteLine($"Wave pool summary:");
		Console.WriteLine($"  waves: total={total}, fmt={withFmt}, data={withData}");
		Console.WriteLine($"  data: {totalDataBytes} bytes ({totalMiB:F2} MiB)");
		Console.WriteLine($"  duration (est): {totalSeconds:F2} sec ({totalSeconds / 60.0:F2} min)");
		Console.WriteLine($"  formatTag: pcm={pcm} ({(total == 0 ? 0 : (pcm * 100.0 / total)):F1}%)");

		PrintTop("sampleRate", bySampleRate);
		PrintTop("channels", byChannels);
		PrintTop("bitsPerSample", byBps);
		PrintTop("formatTag", byFormatTag);
	}

	private static void Increment<T>(System.Collections.Generic.Dictionary<T, int> dict, T key) where T : notnull
	{
		if (dict.TryGetValue(key, out int value)) dict[key] = value + 1;
		else dict.Add(key, 1);
	}

	private static void PrintTop<T>(string name, System.Collections.Generic.Dictionary<T, int> dict) where T : notnull
	{
		if (dict.Count == 0) return;
		var arr = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<T, int>>(dict);
		arr.Sort(static (a, b) => b.Value.CompareTo(a.Value));
		Console.Write($"  {name}: ");
		int n = Math.Min(6, arr.Count);
		for (int i = 0; i < n; i++)
		{
			var kv = arr[i];
			if (i != 0) Console.Write(", ");
			Console.Write($"{kv.Key}={kv.Value}");
		}
		Console.WriteLine();
	}

	private static void DumpInstrumentList(ReadOnlyMemory<byte> bytes)
	{
		var dls = DlsFile.Parse(bytes, resyncOnError: true);

		int count = 0;
		foreach (var list in dls.EnumerateRootLists())
		{
			// DLS instrument list is typically LIST 'lins'
			if (list.TypeId != "lins") continue;

			foreach (var chunk in list.GetResyncEnumerator())
			{
				if (chunk.Id != Consts.LIST) continue;
				if (!RiffContainer.TryParseList(in chunk, out var insList)) continue;
				if (insList.TypeId != "ins ") continue;

				string name = TryGetInfoStringAscii(insList, "INAM") ?? "(no INAM)";
				string meta = BuildInstrumentMeta(dls, insList);
				Console.WriteLine($"{count,4}: {name}{meta}");
				count++;
			}
		}

		Console.WriteLine($"Total instruments: {count}");
	}

	private static void DumpRiffTree(ReadOnlyMemory<byte> bytes)
	{
		// Also validates RIFF header and ensures we can walk the LIST hierarchy.
		var riff = RiffContainer.ParseRiff(bytes.Span);
		DumpContainer(riff, $"{riff.ContainerId}({riff.TypeId})", depth: 0);
	}

	private static void DumpContainer(RiffContainer container, string path, int depth)
	{
		foreach (var chunk in container.GetResyncEnumerator())
		{
			string indent = new string(' ', depth * 2);
			var c = chunk;
			if (c.Id == Consts.LIST && RiffContainer.TryParseList(in c, out var list))
			{
				Console.WriteLine($"{indent}{path}/LIST({list.TypeId})");
				DumpContainer(list, $"{path}/LIST({list.TypeId})", depth + 1);
				continue;
			}

			Console.WriteLine($"{indent}{path}/{c.Id} ({c.Data.Length} bytes)");
		}
	}

	private static string? TryGetInfoStringAscii(RiffContainer container, FourCC infoId)
	{
		if (!DlsRiffInfo.TryGetInfoStringAscii(container, infoId, out string value))
		{
			return null;
		}
		return value;
	}

	private static string BuildInstrumentMeta(DlsFile dls, RiffContainer insContainer)
	{
		string meta;
		if (DlsInstrument.TryGetHeader(insContainer, out var header))
		{
			meta = $" | insh: regions={header.RegionCount}, bank=0x{header.Bank:X8}, program={header.Program}";
		}
		else
		{
			meta = " | (no insh)";
		}

		if (TryGetFirstRegionSummary(dls, insContainer, out string regionSummary))
		{
			meta += regionSummary;
		}

		return meta;
	}

	private static bool TryGetFirstRegionSummary(DlsFile dls, RiffContainer insContainer, out string summary)
	{
		summary = string.Empty;

		bool hasFirst = false;
		DlsRegionHeader rgnh = default;
		DlsWaveLink wlnk = default;
		DlsWaveSample wsmp = default;
		uint waveIndex = 0;
		bool hasRgnh = false;
		bool hasWlnk = false;
		bool hasWsmp = false;
		bool hasWaveIndex = false;
		int regionCount = 0;

		foreach (var region in DlsInstrument.EnumerateRegions(insContainer))
		{
			regionCount++;
			if (hasFirst) continue;

			hasFirst = true;
			hasRgnh = DlsRegion.TryGetHeader(region, out rgnh);
			hasWlnk = DlsRegion.TryGetWaveLink(region, out wlnk);
			hasWsmp = DlsRegion.TryGetWaveSample(region, out wsmp);
			if (hasWlnk)
			{
				waveIndex = wlnk.TableIndex;
				hasWaveIndex = true;
			}
		}

		if (!hasFirst) return false;

		var sb = new StringBuilder();
		sb.Append(" | region0:");
		if (hasRgnh)
		{
			sb.Append($" key={rgnh.KeyLow}-{rgnh.KeyHigh}");
			sb.Append($", vel={rgnh.VelocityLow}-{rgnh.VelocityHigh}");
		}
		if (hasWlnk)
		{
			sb.Append($" waveIndex={wlnk.TableIndex}");
			sb.Append($", channel=0x{wlnk.Channel:X8}");
		}
		if (hasWaveIndex && TryGetWaveSummary(dls, waveIndex, out string waveSummary))
		{
			sb.Append(waveSummary);
		}
		if (hasWsmp)
		{
			sb.Append($" unity={wsmp.UnityNote}");
			if (wsmp.FineTune != 0) sb.Append($", fine={wsmp.FineTune}");
			if (wsmp.LoopCount != 0)
			{
				sb.Append($", loops={wsmp.LoopCount}");
				if (wsmp.HasLoop0)
				{
					sb.Append($" loop0:type={wsmp.Loop0.Type}, start={wsmp.Loop0.Start}, len={wsmp.Loop0.Length}");
				}
			}
		}
		if (regionCount > 1)
		{
			sb.Append($" (+{regionCount - 1} more)");
		}

		summary = sb.ToString();
		return true;
	}

	private static bool TryGetWaveSummary(DlsFile dls, uint waveIndex, out string summary)
	{
		summary = string.Empty;
		if (!DlsWavePool.TryGetWavePool(dls, out var wvpl)) return false;
		if (!DlsWavePool.TryGetWaveByIndex(wvpl, waveIndex, out var wave)) return false;

		var sb = new StringBuilder();
		if (DlsWave.TryGetDataLength(wave, out int dataBytes))
		{
			sb.Append($", data={dataBytes}");
		}
		if (DlsWave.TryGetFormat(wave, out var fmt))
		{
			sb.Append($", {fmt.SamplesPerSec}Hz");
			sb.Append($", ch={fmt.Channels}");
			sb.Append($", bps={fmt.BitsPerSample}");
		}

		if (sb.Length == 0) return false;
		summary = sb.ToString();
		return true;
	}
}
