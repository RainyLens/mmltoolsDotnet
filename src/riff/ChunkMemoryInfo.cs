using System;

public readonly struct ChunkMemoryInfo
{
	public readonly FourCC Id;
	public readonly ReadOnlyMemory<byte> Data;
	public readonly int HeaderOffset;

	public ChunkMemoryInfo(FourCC id, ReadOnlyMemory<byte> data, int headerOffset)
	{
		Id = id;
		Data = data;
		HeaderOffset = headerOffset;
	}
}
