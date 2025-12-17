namespace mml;

public static class MmlThreeChannelParser
{
	/// <summary>
	/// Strict parser for a single block: MML@ch1,ch2,ch3;
	/// - Exactly one MML@ marker (case-insensitive)
	/// - Exactly one terminating ';' and only whitespace after it
	/// - Exactly 3 channels separated by 2 commas
	/// </summary>
	public static bool TryParseStrict(string text, out MmlThreeChannel mml, out MmlParseError error)
	{
		mml = default;
		error = default;

		if (text is null)
		{
			error = new MmlParseError("null", "Input text is null.");
			return false;
		}

		// Allow metadata (comments/headers) before the first MML@ marker.
		// We still enforce: exactly one MML@ block, one ';' terminator, and only whitespace after it.
		int mmlAt = IndexOfMmlAt(text);
		if (mmlAt < 0)
		{
			error = new MmlParseError("missing_mml_at", "Missing 'MML@' marker.");
			return false;
		}

		int secondMmlAt = IndexOfMmlAt(text, startIndex: mmlAt + 4);
		if (secondMmlAt >= 0)
		{
			error = new MmlParseError("multiple_mml_at", "Multiple 'MML@' blocks found; expected exactly one.", secondMmlAt);
			return false;
		}

		int semicolon = text.IndexOf(';', mmlAt + 4);
		if (semicolon < 0)
		{
			error = new MmlParseError("missing_semicolon", "Missing terminating ';'.");
			return false;
		}

		// Ensure only whitespace after the first semicolon.
		for (int i = semicolon + 1; i < text.Length; i++)
		{
			if (!char.IsWhiteSpace(text[i]))
			{
				error = new MmlParseError("trailing_garbage", "Unexpected characters after ';'.", i);
				return false;
			}
		}

		// Body excludes 'MML@' and trailing ';'
		string body = text.Substring(mmlAt + 4, semicolon - (mmlAt + 4));

		// Split into exactly 3 channels by 2 commas.
		int comma1 = body.IndexOf(',');
		if (comma1 < 0)
		{
			error = new MmlParseError("missing_commas", "Expected 3 channels separated by commas (found 0).", 4);
			return false;
		}
		int comma2 = body.IndexOf(',', comma1 + 1);
		if (comma2 < 0)
		{
			error = new MmlParseError("missing_commas", "Expected 3 channels separated by commas (found 1).", 4 + comma1 + 1);
			return false;
		}
		int comma3 = body.IndexOf(',', comma2 + 1);
		if (comma3 >= 0)
		{
			error = new MmlParseError("too_many_commas", "Expected exactly 3 channels (found more than 3).", 4 + comma3);
			return false;
		}

		string ch1 = body.Substring(0, comma1).Trim();
		string ch2 = body.Substring(comma1 + 1, comma2 - (comma1 + 1)).Trim();
		string ch3 = body.Substring(comma2 + 1).Trim();

		mml = new MmlThreeChannel(ch1, ch2, ch3);
		return true;
	}

	private static int IndexOfMmlAt(string s, int startIndex = 0)
		=> s.IndexOf("MML@", startIndex, StringComparison.OrdinalIgnoreCase);
}
