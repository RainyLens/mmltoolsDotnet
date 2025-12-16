using System;
using System.Buffers.Binary;

public readonly struct DlsInstrumentHeader
{
	public readonly uint RegionCount;
	public readonly uint Bank;
	public readonly uint Program;

	public DlsInstrumentHeader(uint regionCount, uint bank, uint program)
	{
		RegionCount = regionCount;
		Bank = bank;
		Program = program;
	}

	public static bool TryParse(ReadOnlySpan<byte> data, out DlsInstrumentHeader header)
	{
		header = default;
		if (data.Length < 12) return false;

		uint regionCount = BinaryPrimitives.ReadUInt32LittleEndian(data);
		uint bank = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
		uint program = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(8));
		header = new DlsInstrumentHeader(regionCount, bank, program);
		return true;
	}
}
