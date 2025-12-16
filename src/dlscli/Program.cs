using System;
using System.IO;
using System.Text;

internal static class Program
{
	public static int Main(string[] args)
	{
		if (args.Length is < 1 or > 2)
		{
			PrintUsage();
			return 2;
		}

		string mode = "instruments";
		string path = args[0];
		if (args.Length == 2)
		{
			mode = args[0];
			path = args[1];
		}

		if (mode is not ("instruments" or "dump"))
		{
			PrintUsage();
			return 2;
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

		DumpInstrumentList(bytes);
		return 0;
	}

	private static void PrintUsage()
	{
		Console.Error.WriteLine("Usage:");
		Console.Error.WriteLine("  dlscli <path-to-dls-file>");
		Console.Error.WriteLine("  dlscli instruments <path-to-dls-file>");
		Console.Error.WriteLine("  dlscli dump <path-to-dls-file>");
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
			if (chunk.Id == Consts.LIST && RiffContainer.TryParseList(in chunk, out var list))
			{
				Console.WriteLine($"{indent}{path}/LIST({list.TypeId})");
				DumpContainer(list, $"{path}/LIST({list.TypeId})", depth + 1);
				continue;
			}

			Console.WriteLine($"{indent}{path}/{chunk.Id} ({chunk.Data.Length} bytes)");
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
