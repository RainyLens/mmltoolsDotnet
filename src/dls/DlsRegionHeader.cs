using System;
using System.Buffers.Binary;

public readonly struct DlsRegionHeader
{
	public readonly ushort KeyLow;
	public readonly ushort KeyHigh;
	public readonly ushort VelocityLow;
	public readonly ushort VelocityHigh;
	public readonly ushort Options;
	public readonly ushort KeyGroup;

	public DlsRegionHeader(ushort keyLow, ushort keyHigh, ushort velocityLow, ushort velocityHigh, ushort options, ushort keyGroup)
	{
		KeyLow = keyLow;
		KeyHigh = keyHigh;
		VelocityLow = velocityLow;
		VelocityHigh = velocityHigh;
		Options = options;
		KeyGroup = keyGroup;
	}

	public static bool TryParse(ReadOnlySpan<byte> data, out DlsRegionHeader header)
	{
		header = default;
		if (data.Length < 12) return false;

		ushort keyLow = BinaryPrimitives.ReadUInt16LittleEndian(data);
		ushort keyHigh = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(2));
		ushort velLow = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(4));
		ushort velHigh = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6));
		ushort options = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(8));
		ushort keyGroup = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(10));

		header = new DlsRegionHeader(keyLow, keyHigh, velLow, velHigh, options, keyGroup);
		return true;
	}
}
