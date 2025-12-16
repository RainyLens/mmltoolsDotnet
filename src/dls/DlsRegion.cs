using System;

public static class DlsRegion
{
	public static bool TryGetHeader(RiffContainer regionContainer, out DlsRegionHeader header)
	{
		header = default;
		foreach (var chunk in regionContainer.GetResyncEnumerator())
		{
			if (chunk.Id != "rgnh") continue;
			return DlsRegionHeader.TryParse(chunk.Data, out header);
		}
		return false;
	}

	public static bool TryGetWaveLink(RiffContainer regionContainer, out DlsWaveLink link)
	{
		link = default;
		foreach (var chunk in regionContainer.GetResyncEnumerator())
		{
			if (chunk.Id != "wlnk") continue;
			return DlsWaveLink.TryParse(chunk.Data, out link);
		}
		return false;
	}

	public static bool TryGetWaveSample(RiffContainer regionContainer, out DlsWaveSample wsmp)
	{
		wsmp = default;
		foreach (var chunk in regionContainer.GetResyncEnumerator())
		{
			if (chunk.Id != "wsmp") continue;
			return DlsWaveSample.TryParse(chunk.Data, out wsmp);
		}
		return false;
	}
}
