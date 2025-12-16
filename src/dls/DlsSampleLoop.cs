using System;
using System.Buffers.Binary;

public readonly struct DlsSampleLoop
{
	public readonly uint Type;
	public readonly uint Start;
	public readonly uint Length;

	public DlsSampleLoop(uint type, uint start, uint length)
	{
		Type = type;
		Start = start;
		Length = length;
	}

	public static bool TryParse(ReadOnlySpan<byte> data, out DlsSampleLoop loop)
	{
		loop = default;
		// WLOOP is typically 16 bytes: cbSize + ulType + ulStart + ulLength.
		if (data.Length < 16) return false;

		// uint cbSize = BinaryPrimitives.ReadUInt32LittleEndian(data);
		uint type = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
		uint start = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(8));
		uint length = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(12));
		loop = new DlsSampleLoop(type, start, length);
		return true;
	}
}
