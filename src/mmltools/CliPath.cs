using System;
using System.IO;

internal static class CliPath
{
	public static string ResolveExistingFile(string path)
	{
		if (string.IsNullOrWhiteSpace(path)) return path;

		// First: as-is (supports absolute and cwd-relative)
		if (File.Exists(path)) return path;

		// If it's just a file name, also try next to the executable.
		if (Path.GetDirectoryName(path) is null or "")
		{
			string candidate = Path.Combine(AppContext.BaseDirectory, path);
			if (File.Exists(candidate)) return candidate;
		}

		return path;
	}

	public static string DefaultOutPath(string inputPath, string extensionWithDot)
	{
		string cwd = Directory.GetCurrentDirectory();
		string outDir = Path.Combine(cwd, "out");
		Directory.CreateDirectory(outDir);

		string baseName = Path.GetFileNameWithoutExtension(inputPath);
		return Path.Combine(outDir, baseName + extensionWithDot);
	}

	public static string DefaultOutDirForExtractWaves(string dlsPath)
	{
		string cwd = Directory.GetCurrentDirectory();
		string outDir = Path.Combine(cwd, "out");
		Directory.CreateDirectory(outDir);

		string baseName = Path.GetFileNameWithoutExtension(dlsPath);
		return Path.Combine(outDir, baseName + "_waves");
	}

	public static bool LooksLikeFilePath(string value)
	{
		if (string.IsNullOrWhiteSpace(value)) return false;
		return value.IndexOfAny(new[] { '\\', '/' }) >= 0 || value.Contains('.', StringComparison.Ordinal);
	}
}
