using System;
using System.Buffers.Binary;
using System.IO;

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

				string name = TryGetInfoString(insList, "INAM") ?? "(no INAM)";
				string meta = TryGetInshSummary(insList) ?? "";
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

	private static string? TryGetInfoString(RiffContainer container, FourCC infoId)
	{
		// Look for LIST 'INFO'
		foreach (var chunk in container.GetResyncEnumerator())
		{
			if (chunk.Id != Consts.LIST) continue;
			if (!RiffContainer.TryParseList(in chunk, out var infoList)) continue;
			if (infoList.TypeId != "INFO") continue;

			foreach (var infoChunk in infoList.GetResyncEnumerator())
			{
				if (infoChunk.Id != infoId) continue;

				// RIFF INFO strings are typically NUL-terminated.
				ReadOnlySpan<byte> data = infoChunk.Data;
				int nul = data.IndexOf((byte)0);
				if (nul >= 0) data = data.Slice(0, nul);
				if (data.Length == 0) return string.Empty;

				return System.Text.Encoding.ASCII.GetString(data);
			}
		}

		return null;
	}

	private static string? TryGetInshSummary(RiffContainer insContainer)
	{
		foreach (var chunk in insContainer.GetResyncEnumerator())
		{
			// DLS instrument header chunk is typically 'insh'
			if (chunk.Id != "insh") continue;
			ReadOnlySpan<byte> data = chunk.Data;
			if (data.Length < 12) return " | insh(too small)";

			uint u0 = BinaryPrimitives.ReadUInt32LittleEndian(data);
			uint u1 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
			uint u2 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(8));

			// Common interpretation (DLS1/2): regions, bank, instrument (program)
			return $" | insh: regions={u0}, bank=0x{u1:X8}, program={u2}";
		}

		return null;
	}
}
