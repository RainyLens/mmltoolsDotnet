using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using mml;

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

		// Strict 3-channel single-block format: MML@ch1,ch2,ch3;
		// Allow users to pass this directly without pre-converting.
		if (TryConvertStrictThreeChannel(text, out string combined))
		{
			return combined;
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

		// Strict 3-channel single-block format: MML@ch1,ch2,ch3;
		if (TryConvertStrictThreeChannel(text, out string combined))
		{
			return combined;
		}

		if (text.Contains("[Channel", StringComparison.OrdinalIgnoreCase))
		{
			return Convert3MleToCombinedMml(text);
		}
		return text;
	}

	private static bool TryConvertStrictThreeChannel(string text, out string combined)
	{
		combined = string.Empty;
		if (text is null) return false;
		// Allow metadata before the first MML@.
		if (text.IndexOf("MML@", StringComparison.OrdinalIgnoreCase) < 0) return false;
		if (!MmlThreeChannelParser.TryParseStrict(text, out MmlThreeChannel mml, out _)) return false;
		combined = string.Concat(mml.Channel1, ",", mml.Channel2, ",", mml.Channel3, ";");
		return true;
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
