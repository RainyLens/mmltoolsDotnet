using System;
using System.IO;

internal static class BenchmarkAssets
{
	public static string FindFile(string fileName)
	{
		// Prefer the output directory (we copy assets there).
		string baseDir = AppContext.BaseDirectory;
		string direct = Path.Combine(baseDir, fileName);
		if (File.Exists(direct)) return direct;

		// Fallback: walk parents to support running from repository root or other layouts.
		string? dir = baseDir;
		for (int i = 0; i < 8 && dir is not null; i++)
		{
			string candidate = Path.Combine(dir, fileName);
			if (File.Exists(candidate)) return candidate;
			dir = Directory.GetParent(dir)?.FullName;
		}

		throw new FileNotFoundException($"Benchmark asset not found: {fileName}");
	}

	public static string? FindOptionalFile(string fileName)
	{
		try
		{
			string baseDir = AppContext.BaseDirectory;
			string direct = Path.Combine(baseDir, fileName);
			if (File.Exists(direct)) return direct;

			string? dir = baseDir;
			for (int i = 0; i < 8 && dir is not null; i++)
			{
				string candidate = Path.Combine(dir, fileName);
				if (File.Exists(candidate)) return candidate;
				dir = Directory.GetParent(dir)?.FullName;
			}
		}
		catch
		{
			// Best-effort only.
		}

		return null;
	}
}
