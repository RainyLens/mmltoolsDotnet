using System;
using System.Text;

public static class DlsRiffInfo
{
	public static bool TryGetInfoStringAscii(RiffContainer container, FourCC infoId, out string value)
	{
		value = null!;

		foreach (var chunk in container.GetResyncEnumerator())
		{
			if (chunk.Id != Consts.LIST) continue;
			ReadOnlySpan<byte> payload = chunk.Data;
			if (payload.Length < 4) continue;

			uint typeValue = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(payload);
			var typeId = new FourCC(typeValue);
			if (typeId != "INFO") continue;

			var infoChunks = new ChunkEnumerator(payload.Slice(4), resyncOnError: true);
			while (infoChunks.MoveNext())
			{
				var infoChunk = infoChunks.Current;
				if (infoChunk.Id != infoId) continue;

				ReadOnlySpan<byte> data = infoChunk.Data;
				int nul = data.IndexOf((byte)0);
				if (nul >= 0) data = data.Slice(0, nul);
				value = data.Length == 0 ? string.Empty : Encoding.ASCII.GetString(data);
				return true;
			}
		}

		return false;
	}
}
