using System;

public static class DlsWave
{
	public static bool TryGetChunkData(RiffContainer waveContainer, FourCC id, out ReadOnlySpan<byte> data)
	{
		data = default;
		foreach (var chunk in waveContainer.GetResyncEnumerator())
		{
			if (chunk.Id != id) continue;
			data = chunk.Data;
			return true;
		}
		return false;
	}

	public static bool TryGetFormat(RiffContainer waveContainer, out DlsWaveFormat format)
	{
		format = default;
		foreach (var chunk in waveContainer.GetResyncEnumerator())
		{
			if (chunk.Id != "fmt ") continue;
			return DlsWaveFormat.TryParse(chunk.Data, out format);
		}
		return false;
	}

	public static bool TryGetDataLength(RiffContainer waveContainer, out int byteLength)
	{
		byteLength = 0;
		foreach (var chunk in waveContainer.GetResyncEnumerator())
		{
			if (chunk.Id != "data") continue;
			byteLength = chunk.Data.Length;
			return true;
		}
		return false;
	}

	public static bool TryGetName(RiffContainer waveContainer, out string name)
		=> DlsRiffInfo.TryGetInfoStringAscii(waveContainer, "INAM", out name);
}
