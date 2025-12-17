using System;
using System.Buffers.Binary;

public static class DlsArticulation
{
	// From Windows SDK dls1.h
	private const ushort CONN_DST_EG1_RELEASETIME = 0x0209;

	/// <summary>
	/// Parses an 'art1' connection list and returns EG1 release time in timecents if present.
	/// </summary>
	public static bool TryGetEg1ReleaseTimeCents(ReadOnlySpan<byte> art1Data, out int timecents)
	{
		timecents = 0;

		// CONNECTIONLIST:
		// cbSize(u32) + cConnections(u32) + CONNECTION[cConnections]
		// CONNECTION:
		// usSource(u16) + usControl(u16) + usDestination(u16) + usTransform(u16) + lScale(i32)
		if (art1Data.Length < 8) return false;

		uint cbSize = BinaryPrimitives.ReadUInt32LittleEndian(art1Data);
		uint count = BinaryPrimitives.ReadUInt32LittleEndian(art1Data.Slice(4));
		if (cbSize < 8) return false;
		if (count > 4096) return false;

		ReadOnlySpan<byte> blocks = art1Data.Slice(8);
		int needed = checked((int)count) * 12;
		if (blocks.Length < needed) return false;
		blocks = blocks.Slice(0, needed);

		bool found = false;
		int last = 0;
		for (int i = 0; i < blocks.Length; i += 12)
		{
			ushort destination = BinaryPrimitives.ReadUInt16LittleEndian(blocks.Slice(i + 4));
			if (destination != CONN_DST_EG1_RELEASETIME) continue;

			int scale = unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(blocks.Slice(i + 8)));
			last = scale;
			found = true;
		}

		if (!found) return false;
		timecents = last;
		return true;
	}

	/// <summary>
	/// Converts DLS timecents to seconds: seconds = 2^(timecents/1200).
	/// timecents=0 => 1 sec.
	/// </summary>
	public static double TimecentsToSeconds(int timecents)
	{
		// Avoid extreme exponents.
		double tc = Math.Clamp(timecents, -12000, 12000);
		return Math.Pow(2.0, tc / 1200.0);
	}
}
