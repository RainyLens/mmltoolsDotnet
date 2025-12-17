namespace mml;

/// <summary>
/// A normalized 3-channel MML block: MML@ch1,ch2,ch3;
/// </summary>
public readonly struct MmlThreeChannel
{
	public string Channel1 { get; }
	public string Channel2 { get; }
	public string Channel3 { get; }

	public MmlThreeChannel(string channel1, string channel2, string channel3)
	{
		Channel1 = channel1 ?? string.Empty;
		Channel2 = channel2 ?? string.Empty;
		Channel3 = channel3 ?? string.Empty;
	}

	public override string ToString() => $"MML@{Channel1},{Channel2},{Channel3};";
}
