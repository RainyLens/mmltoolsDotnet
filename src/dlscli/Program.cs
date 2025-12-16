using System;
using System.IO;
using System.Text;
using Spectre.Console;
using Spectre.Console.Cli;

internal static class Program
{
	public static int Main(string[] args)
	{
		var app = new CommandApp();
		app.Configure(config =>
		{
			config.SetApplicationName("dlscli");
			config.ValidateExamples();

			config.AddCommand<InstrumentsCommand>("instruments")
				.WithDescription("List instruments in a DLS file.")
				.WithExample(["instruments", ".\\file.dls"]);

			config.AddCommand<DumpCommand>("dump")
				.WithDescription("Dump RIFF/LIST tree of a DLS file.")
				.WithExample(["dump", ".\\file.dls"]);
		});

		try
		{
			// Keep backward compatibility with the old UX:
			// `dlscli <path>` behaves like `dlscli instruments <path>`.
			string[] effectiveArgs = args;
			if (args.Length == 1 && args[0] is not ("instruments" or "dump") && !(args[0].Length > 0 && args[0][0] == '-'))
			{
				effectiveArgs = ["instruments", args[0]];
			}
			return app.Run(effectiveArgs);
		}
		catch (Exception ex)
		{
			AnsiConsole.MarkupLine($"[red]Error:[/] {Escape(ex.Message)}");
			return 1;
		}
	}

	private static string Escape(string text) => Markup.Escape(text ?? string.Empty);

	private sealed class PathSettings : CommandSettings
	{
		[CommandArgument(0, "<path>")]
		public string Path { get; init; } = string.Empty;
	}

	private sealed class InstrumentsCommand : Command<PathSettings>
	{
		public override int Execute(CommandContext context, PathSettings settings)
		{
			if (string.IsNullOrWhiteSpace(settings.Path))
			{
				AnsiConsole.MarkupLine("[red]Error:[/] Missing <path> argument.");
				return 2;
			}

			if (!File.Exists(settings.Path))
			{
				AnsiConsole.MarkupLine("[red]Error:[/] File not found.");
				return 2;
			}

			byte[] bytes = File.ReadAllBytes(settings.Path);
			DumpInstrumentList(bytes);
			return 0;
		}
	}

	private sealed class DumpCommand : Command<PathSettings>
	{
		public override int Execute(CommandContext context, PathSettings settings)
		{
			if (string.IsNullOrWhiteSpace(settings.Path))
			{
				AnsiConsole.MarkupLine("[red]Error:[/] Missing <path> argument.");
				return 2;
			}

			if (!File.Exists(settings.Path))
			{
				AnsiConsole.MarkupLine("[red]Error:[/] File not found.");
				return 2;
			}

			byte[] bytes = File.ReadAllBytes(settings.Path);
			DumpRiffTree(bytes);
			return 0;
		}
	}

	private static void DumpInstrumentList(ReadOnlyMemory<byte> bytes)
	{
		var dls = DlsFile.Parse(bytes, resyncOnError: true);

		var table = new Table();
		table.AddColumn("#");
		table.AddColumn("Name");
		table.AddColumn("Details");

		int count = 0;
		foreach (var list in dls.EnumerateRootLists())
		{
			if (list.TypeId != "lins") continue;

			foreach (var chunk in list.GetResyncEnumerator())
			{
				if (chunk.Id != Consts.LIST) continue;
				if (!RiffContainer.TryParseList(in chunk, out var insList)) continue;
				if (insList.TypeId != "ins ") continue;

				string name = TryGetInfoStringAscii(insList, "INAM") ?? "(no INAM)";
				string meta = BuildInstrumentMeta(insList);

				table.AddRow(
					count.ToString(),
					Escape(name),
					Escape(meta));
				count++;
			}
		}

		AnsiConsole.Write(table);
		AnsiConsole.MarkupLine($"Total instruments: [green]{count}[/]");
	}

	private static void DumpRiffTree(ReadOnlyMemory<byte> bytes)
	{
		var riff = RiffContainer.ParseRiff(bytes.Span);
		var rootLabel = $"{riff.ContainerId}({riff.TypeId})";
		var tree = new Tree(Escape(rootLabel));
		PopulateTree(tree, riff, rootLabel);
		AnsiConsole.Write(tree);
	}

	private static void PopulateTree(Tree tree, RiffContainer container, string path)
	{
		foreach (var chunk in container.GetResyncEnumerator())
		{
			if (chunk.Id == Consts.LIST && RiffContainer.TryParseList(in chunk, out var list))
			{
				string label = $"{path}/LIST({list.TypeId})";
				var child = tree.AddNode(Escape(label));
				PopulateTree(child, list, label);
				continue;
			}

			tree.AddNode(Escape($"{path}/{chunk.Id} ({chunk.Data.Length} bytes)"));
		}
	}

	private static void PopulateTree(TreeNode node, RiffContainer container, string path)
	{
		foreach (var chunk in container.GetResyncEnumerator())
		{
			if (chunk.Id == Consts.LIST && RiffContainer.TryParseList(in chunk, out var list))
			{
				string label = $"{path}/LIST({list.TypeId})";
				var child = node.AddNode(Escape(label));
				PopulateTree(child, list, label);
				continue;
			}

			node.AddNode(Escape($"{path}/{chunk.Id} ({chunk.Data.Length} bytes)"));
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

	private static string BuildInstrumentMeta(RiffContainer insContainer)
	{
		string meta;
		if (DlsInstrument.TryGetHeader(insContainer, out var header))
		{
			meta = $"insh: regions={header.RegionCount}, bank=0x{header.Bank:X8}, program={header.Program}";
		}
		else
		{
			meta = "(no insh)";
		}

		if (TryGetFirstRegionSummary(insContainer, out string regionSummary))
		{
			meta += regionSummary;
		}

		return meta;
	}

	private static bool TryGetFirstRegionSummary(RiffContainer insContainer, out string summary)
	{
		summary = string.Empty;

		bool hasFirst = false;
		DlsRegionHeader rgnh = default;
		DlsWaveLink wlnk = default;
		DlsWaveSample wsmp = default;
		bool hasRgnh = false;
		bool hasWlnk = false;
		bool hasWsmp = false;
		int regionCount = 0;

		foreach (var region in DlsInstrument.EnumerateRegions(insContainer))
		{
			regionCount++;
			if (hasFirst) continue;

			hasFirst = true;
			hasRgnh = DlsRegion.TryGetHeader(region, out rgnh);
			hasWlnk = DlsRegion.TryGetWaveLink(region, out wlnk);
			hasWsmp = DlsRegion.TryGetWaveSample(region, out wsmp);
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
}
