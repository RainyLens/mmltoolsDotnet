namespace mml;

public readonly struct MmlParseError
{
	public string Code { get; }
	public string Message { get; }
	public int Position { get; }

	public MmlParseError(string code, string message, int position = -1)
	{
		Code = code;
		Message = message;
		Position = position;
	}

	public override string ToString()
	{
		return Position >= 0 ? $"{Code} (pos {Position}): {Message}" : $"{Code}: {Message}";
	}
}
