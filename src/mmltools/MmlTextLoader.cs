using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal static class MmlTextLoader
{
	public static string LoadAsCombinedMmlFromArg(string mmlOrPath)
	{
		string text;
		if (File.Exists(mmlOrPath))
		{
			text = File.ReadAllText(mmlOrPath);
		}
		else
		{
			text = mmlOrPath;
		}

		if (text.Contains("[Channel", StringComparison.OrdinalIgnoreCase))
		{
			return Convert3MleToCombinedMml(text);
		}
		return text;
	}

	public static string LoadAsCombinedMmlFromPath(string path)
	{
		if (!File.Exists(path)) throw new FileNotFoundException("Input file not found.", path);
		string text = File.ReadAllText(path);
		if (text.Contains("[Channel", StringComparison.OrdinalIgnoreCase))
		{
			return Convert3MleToCombinedMml(text);
		}
		return text;
	}

	private static string Convert3MleToCombinedMml(string text)
	{
		var channels = new List<string>();
		using var sr = new StringReader(text);
		string? line;
		bool inChannel = false;
		var cur = new StringBuilder();
		while ((line = sr.ReadLine()) is not null)
		{
			string t = line.Trim();
			if (t.StartsWith("[3MLE EXTENSION]", StringComparison.OrdinalIgnoreCase)) break;

			if (t.StartsWith('[') && t.EndsWith(']'))
			{
				if (inChannel)
				{
					channels.Add(cur.ToString());
					cur.Clear();
				}

				inChannel = t.StartsWith("[Channel", StringComparison.OrdinalIgnoreCase);
				continue;
			}

			if (!inChannel) continue;
			if (t.Length == 0) continue;
			cur.Append(t);
		}

		if (inChannel && cur.Length != 0) channels.Add(cur.ToString());
		if (channels.Count == 0) return string.Empty;

		for (int i = 0; i < channels.Count; i++)
		{
			channels[i] = channels[i].Trim().TrimEnd(',').TrimEnd(';').Trim();
		}

		return string.Join(",", channels) + ";";
	}
}
