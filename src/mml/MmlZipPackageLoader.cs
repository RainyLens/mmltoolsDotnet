using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace mml;

public static class MmlZipPackageLoader
{
	/// <summary>
	/// Loads a zip package where each *.mml or *.txt file represents one instrument instance.
	/// File content rules:
	/// - .txt: must be a single strict block: MML@ch1,ch2,ch3;
	/// - .mml: can be either strict MML@ch1,ch2,ch3; OR legacy combined MML (ch1,ch2,ch3;)
	///         OR a single-track score (mapped to ch1, ch2/ch3 empty).
	/// </summary>
	public static MmlPackageLoadResult LoadFromZipFile(string zipPath)
	{
		var result = new MmlPackageLoadResult();
		if (!File.Exists(zipPath))
		{
			result.Diagnostics.Add($"File not found: {zipPath}");
			return result;
		}

		using var fs = File.OpenRead(zipPath);
		return LoadFromZipStream(fs, zipPath);
	}

	public static MmlPackageLoadResult LoadFromZipStream(Stream zipStream, string? sourceNameForErrors = null)
	{
		var result = new MmlPackageLoadResult();

		ZipArchive zip;
		try
		{
			zip = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);
		}
		catch (Exception ex)
		{
			result.Diagnostics.Add($"Invalid zip archive{(sourceNameForErrors is null ? "" : $" '{sourceNameForErrors}'")}: {ex.Message}");
			return result;
		}

		using (zip)
		{
			var nameSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			int found = 0;

			foreach (var entry in zip.Entries)
			{
				if (string.IsNullOrEmpty(entry.Name)) continue; // directory
				if (!IsMmlTextEntry(entry.Name)) continue;

				found++;
				string partName = Path.GetFileNameWithoutExtension(entry.Name);
				if (partName.Length == 0)
				{
					result.Diagnostics.Add($"Entry '{entry.FullName}': invalid part name.");
					continue;
				}

				if (!nameSet.Add(partName))
				{
					result.Diagnostics.Add($"Duplicate part name '{partName}' (case-insensitive). Each file represents one instrument instance.");
					continue;
				}

				string text;
				try
				{
					using var reader = new StreamReader(entry.Open());
					text = reader.ReadToEnd();
				}
				catch (Exception ex)
				{
					result.Diagnostics.Add($"Entry '{entry.FullName}': failed to read: {ex.Message}");
					continue;
				}

				if (!MmlThreeChannelParser.TryParseStrict(text, out var mml, out var error))
				{
					// 3MLE-style files: allow for both .mml and .txt (common in the wild).
					bool looks3mle = LooksLike3Mle(text);
					MmlParseError mleError = default;
					bool parsed3mle = looks3mle && TryParse3MleToThreeChannel(text, out mml, out mleError);
					if (parsed3mle)
					{
						// parsed OK
					}
					// Allow omitting MML@ only for .mml entries.
					else if (Path.GetExtension(entry.Name).Equals(".mml", StringComparison.OrdinalIgnoreCase)
						&& error.Code is "missing_mml_at")
					{
						if (!TryParseImplicitMml(text, out mml, out var implicitError))
						{
							result.Diagnostics.Add($"Entry '{entry.FullName}': {implicitError}");
							continue;
						}
					}
					else
					{
						// If it looked like 3MLE but failed, report that error (more actionable).
						if (looks3mle)
						{
							result.Diagnostics.Add($"Entry '{entry.FullName}': {mleError}");
						}
						else
						{
							result.Diagnostics.Add($"Entry '{entry.FullName}': {error}");
						}
						continue;
					}
				}

				result.Parts.Add(new MmlPart(partName, mml));
			}

			if (found == 0)
			{
				result.Diagnostics.Add("No .mml or .txt files found in zip. Each file should be an instrument instance (e.g. piano1.mml or piano1.txt).");
			}
		}

		return result;
	}

	private static bool IsMmlTextEntry(string fileName)
	{
		string ext = Path.GetExtension(fileName);
		return ext.Equals(".mml", StringComparison.OrdinalIgnoreCase)
			|| ext.Equals(".txt", StringComparison.OrdinalIgnoreCase);
	}

	private static bool TryParseImplicitMml(string text, out MmlThreeChannel mml, out MmlParseError error)
	{
		mml = default;
		error = default;

		if (text is null)
		{
			error = new MmlParseError("null", "Input text is null.");
			return false;
		}

		string trimmed = text.Trim();
		if (trimmed.Length == 0)
		{
			error = new MmlParseError("empty", "Input is empty.");
			return false;
		}

		// Legacy combined MML usually ends with ';' but may omit it.
		int semicolon = trimmed.IndexOf(';');
		string body;
		if (semicolon >= 0)
		{
			for (int i = semicolon + 1; i < trimmed.Length; i++)
			{
				if (!char.IsWhiteSpace(trimmed[i]))
				{
					error = new MmlParseError("trailing_garbage", "Unexpected characters after ';'.", i);
					return false;
				}
			}
			body = trimmed.Substring(0, semicolon);
		}
		else
		{
			body = trimmed;
		}

		// Split into up to 3 tracks by commas.
		string ch1 = string.Empty;
		string ch2 = string.Empty;
		string ch3 = string.Empty;

		int comma1 = body.IndexOf(',');
		if (comma1 < 0)
		{
			// Single-track score => map to ch1.
			ch1 = body.Trim();
			mml = new MmlThreeChannel(ch1, ch2, ch3);
			return true;
		}

		int comma2 = body.IndexOf(',', comma1 + 1);
		if (comma2 < 0)
		{
			// Two tracks => map to ch1/ch2.
			ch1 = body.Substring(0, comma1).Trim();
			ch2 = body.Substring(comma1 + 1).Trim();
			mml = new MmlThreeChannel(ch1, ch2, ch3);
			return true;
		}

		int comma3 = body.IndexOf(',', comma2 + 1);
		if (comma3 >= 0)
		{
			error = new MmlParseError("too_many_tracks", "Expected at most 3 tracks in a .mml entry when omitting 'MML@'.");
			return false;
		}

		ch1 = body.Substring(0, comma1).Trim();
		ch2 = body.Substring(comma1 + 1, comma2 - (comma1 + 1)).Trim();
		ch3 = body.Substring(comma2 + 1).Trim();
		mml = new MmlThreeChannel(ch1, ch2, ch3);
		return true;
	}

	private static bool LooksLike3Mle(string text)
		=> text is not null && text.IndexOf("[Channel", StringComparison.OrdinalIgnoreCase) >= 0;

	private static bool TryParse3MleToThreeChannel(string text, out MmlThreeChannel mml, out MmlParseError error)
	{
		mml = default;
		error = default;
		if (text is null)
		{
			error = new MmlParseError("null", "Input text is null.");
			return false;
		}

		// Extract [ChannelN] sections similarly to mmltools' converter, but return up to 3 channels.
		var channels = new List<string>(3);
		using var sr = new StringReader(text);
		string? line;
		bool inChannel = false;
		var cur = new System.Text.StringBuilder();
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
					if (channels.Count >= 3)
					{
						// We only need the first 3 channels.
						break;
					}
				}

				inChannel = t.StartsWith("[Channel", StringComparison.OrdinalIgnoreCase);
				continue;
			}

			if (!inChannel) continue;
			if (t.Length == 0) continue;
			cur.Append(t);
		}

		if (inChannel && cur.Length != 0 && channels.Count < 3) channels.Add(cur.ToString());
		if (channels.Count == 0)
		{
			error = new MmlParseError("invalid_3mle", "No [ChannelN] sections found (or they were empty).");
			return false;
		}

		for (int i = 0; i < channels.Count; i++)
		{
			channels[i] = channels[i].Trim().TrimEnd(',').TrimEnd(';').Trim();
		}

		string ch1 = channels.Count >= 1 ? channels[0] : string.Empty;
		string ch2 = channels.Count >= 2 ? channels[1] : string.Empty;
		string ch3 = channels.Count >= 3 ? channels[2] : string.Empty;
		mml = new MmlThreeChannel(ch1, ch2, ch3);
		return true;
	}
}
