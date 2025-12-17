using System;

internal static class Program
{
	public static int Main(string[] args)
	{
		if (args.Length == 0 || IsHelp(args[0]))
		{
			PrintUsage();
			return args.Length == 0 ? 2 : 0;
		}

		string group = args[0].ToLowerInvariant();
		string[] rest = Slice(args, 1);

		try
		{
			switch (group)
			{
				case "dls":
					return DlsCommands.Run(rest);
				case "synth":
					return SynthCommands.Run(rest);
				case "mml":
					return MmlCommands.Run(rest);
				default:
					Console.Error.WriteLine($"Unknown command group: {args[0]}");
					PrintUsage();
					return 2;
			}
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine(ex.Message);
			return 1;
		}
	}

	private static void PrintUsage()
	{
		Console.Error.WriteLine("Usage:");
		Console.Error.WriteLine("  mml-tools dls <subcommand> ...");
		Console.Error.WriteLine("  mml-tools synth <subcommand> ...");
		Console.Error.WriteLine("  mml-tools mml <subcommand> ...");
		Console.Error.WriteLine();
		Console.Error.WriteLine("DLS:");
		Console.Error.WriteLine("  mml-tools dls [path-to-dls-file] [--no-prompt]");
		Console.Error.WriteLine("  mml-tools dls instruments [path-to-dls-file] [--no-prompt]");
		Console.Error.WriteLine("  mml-tools dls dump [path-to-dls-file] [--no-prompt]");
		Console.Error.WriteLine("  mml-tools dls extract-waves [path-to-dls-file] [output-dir] [--no-prompt]");
		Console.Error.WriteLine("  mml-tools dls report-waves [path-to-dls-file] [--no-prompt]");
		Console.Error.WriteLine();
		Console.Error.WriteLine("Synth:");
		Console.Error.WriteLine("  mml-tools synth render [path-to-dls] [mml-or-mml.txt] [out.wav] [seconds] [--track-tempo] [--no-prompt]");
		Console.Error.WriteLine();
		Console.Error.WriteLine("MML:");
		Console.Error.WriteLine("  mml-tools mml export-midi [--track-tempo] [--n-offset <int>] [input.mml] [out.mid] [--no-prompt]");
		Console.Error.WriteLine("  mml-tools mml compare-midi [--track-tempo] [--n-offset <int>] <input.mml> <reference.mid>");
	}

	private static bool IsHelp(string arg)
		=> arg.Equals("-h", StringComparison.OrdinalIgnoreCase)
		|| arg.Equals("--help", StringComparison.OrdinalIgnoreCase)
		|| arg.Equals("help", StringComparison.OrdinalIgnoreCase);

	private static string[] Slice(string[] args, int start)
	{
		if (start >= args.Length) return Array.Empty<string>();
		int len = args.Length - start;
		var dst = new string[len];
		Array.Copy(args, start, dst, 0, len);
		return dst;
	}
}
