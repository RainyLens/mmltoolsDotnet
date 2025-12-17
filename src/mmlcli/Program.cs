using System;
using System.IO;
using mml;

internal static class Program
{
	public static int Main(string[] args)
	{
		if (args.Length < 1 || args.Length > 2)
		{
			PrintUsage();
			return 2;
		}

		string mode = "validate";
		string path = args[0];
		if (args.Length == 2)
		{
			mode = args[0];
			path = args[1];
		}

		if (mode is not ("validate" or "validate-zip" or "validate-mml" or "list"))
		{
			PrintUsage();
			return 2;
		}

		if (!File.Exists(path))
		{
			Console.Error.WriteLine($"File not found: {path}");
			return 2;
		}

		string ext = Path.GetExtension(path);
		if (mode == "validate")
		{
			if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase)) mode = "validate-zip";
			else mode = "validate-mml";
		}

		switch (mode)
		{
			case "validate-zip":
				return ValidateZip(path);
			case "validate-mml":
				return ValidateMml(path);
			case "list":
				return ListZip(path);
			default:
				PrintUsage();
				return 2;
		}
	}

	private static void PrintUsage()
	{
		Console.Error.WriteLine("Usage:");
		Console.Error.WriteLine("  mmlcli <path-to-zip-or-mml>");
		Console.Error.WriteLine("  mmlcli validate <path-to-zip-or-mml>");
		Console.Error.WriteLine("  mmlcli validate-zip <path-to-zip>");
		Console.Error.WriteLine("  mmlcli validate-mml <path-to-mml>");
		Console.Error.WriteLine("  mmlcli list <path-to-zip>");
	}

	private static int ValidateZip(string path)
	{
		var result = MmlZipPackageLoader.LoadFromZipFile(path);
		if (!result.Success)
		{
			foreach (var d in result.Diagnostics)
			{
				Console.Error.WriteLine(d);
			}
			return 1;
		}

		Console.WriteLine($"OK: parts={result.Parts.Count}");
		foreach (var p in result.Parts)
		{
			Console.WriteLine($"- {p.Name}");
		}
		return 0;
	}

	private static int ListZip(string path)
	{
		return ValidateZip(path);
	}

	private static int ValidateMml(string path)
	{
		string text = File.ReadAllText(path);
		if (!MmlThreeChannelParser.TryParseStrict(text, out var mml, out var error))
		{
			Console.Error.WriteLine(error.ToString());
			return 1;
		}

		Console.WriteLine("OK");
		Console.WriteLine($"ch1 len={mml.Channel1.Length}, ch2 len={mml.Channel2.Length}, ch3 len={mml.Channel3.Length}");
		return 0;
	}
}
