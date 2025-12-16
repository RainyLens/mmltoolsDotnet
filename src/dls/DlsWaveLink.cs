using System;
using System.Buffers.Binary;

public readonly struct DlsWaveLink
{
	public readonly ushort Options;
	public readonly ushort PhaseGroup;
	public readonly uint Channel;
	public readonly uint TableIndex;

	public DlsWaveLink(ushort options, ushort phaseGroup, uint channel, uint tableIndex)
	{
		Options = options;
		PhaseGroup = phaseGroup;
		Channel = channel;
		TableIndex = tableIndex;
	}

	public static bool TryParse(ReadOnlySpan<byte> data, out DlsWaveLink link)
	{
		link = default;
		if (data.Length < 12) return false;

		ushort options = BinaryPrimitives.ReadUInt16LittleEndian(data);
		ushort phaseGroup = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(2));
		uint channel = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
		uint tableIndex = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(8));

		link = new DlsWaveLink(options, phaseGroup, channel, tableIndex);
		return true;
	}
}
