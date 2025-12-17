using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

internal static class CliPick
{
	public static string? PickFileFromExeDir(
		IReadOnlyList<string> searchPatterns,
		string description,
		bool noPrompt)
	{
		string dir = AppContext.BaseDirectory;
		var files = new List<string>();
		foreach (string pattern in searchPatterns)
		{
			try
			{
				files.AddRange(Directory.EnumerateFiles(dir, pattern, SearchOption.TopDirectoryOnly));
			}
			catch
			{
				// ignore
			}
		}

		files = files
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
			.ToList();

		if (files.Count == 0) return null;
		if (files.Count == 1) return files[0];
		if (noPrompt) return files[0];

		string? filter = null;
		List<string> view = files;
		PrintList(view, description, dir, filter);

		while (true)
		{
			Console.Write("Select index (empty=0) or type filter text (! to reset): ");
			string? line = Console.ReadLine();
			if (string.IsNullOrWhiteSpace(line)) return view[0];

			line = line.Trim();
			if (line == "!")
			{
				filter = null;
				view = files;
				PrintList(view, description, dir, filter);
				continue;
			}

			if (int.TryParse(line, out int idx) && (uint)idx < (uint)view.Count)
			{
				return view[idx];
			}

			// Apply substring filter (case-insensitive) against the file name.
			string nextFilter = line;
			var filtered = files
				.Where(f => Path.GetFileName(f).Contains(nextFilter, StringComparison.OrdinalIgnoreCase))
				.ToList();
			if (filtered.Count == 0)
			{
				Console.WriteLine($"No matches for filter: {nextFilter}");
				continue;
			}

			filter = nextFilter;
			view = filtered;
			PrintList(view, description, dir, filter);
		}
	}

	private static void PrintList(List<string> files, string description, string dir, string? filter)
	{
		string suffix = string.IsNullOrWhiteSpace(filter) ? string.Empty : $" (filter: {filter})";
		Console.WriteLine($"Found {files.Count} {description} files in: {dir}{suffix}");

		const int maxShow = 50;
		int shown = Math.Min(maxShow, files.Count);
		for (int i = 0; i < shown; i++)
		{
			string fullPath = files[i];
			string name = Path.GetFileName(fullPath);
			string meta = string.Empty;
			try
			{
				var fi = new FileInfo(fullPath);
				long bytes = fi.Exists ? fi.Length : 0;
				DateTime dt = fi.Exists ? fi.LastWriteTime : DateTime.MinValue;
				meta = $" | {(bytes / 1024.0):F1} KiB | {dt:yyyy-MM-dd HH:mm}";
			}
			catch
			{
				// ignore
			}
			Console.WriteLine($"  [{i}] {name}{meta}");
		}

		if (files.Count > shown)
		{
			Console.WriteLine($"  ... ({files.Count - shown} more not shown)");
		}
	}
}
