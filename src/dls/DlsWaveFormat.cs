using System;
using System.Buffers.Binary;

public readonly struct DlsWaveFormat
{
	public readonly ushort FormatTag;
	public readonly ushort Channels;
	public readonly uint SamplesPerSec;
	public readonly uint AvgBytesPerSec;
	public readonly ushort BlockAlign;
	public readonly ushort BitsPerSample;

	public DlsWaveFormat(
		ushort formatTag,
		ushort channels,
		uint samplesPerSec,
		uint avgBytesPerSec,
		ushort blockAlign,
		ushort bitsPerSample)
	{
		FormatTag = formatTag;
		Channels = channels;
		SamplesPerSec = samplesPerSec;
		AvgBytesPerSec = avgBytesPerSec;
		BlockAlign = blockAlign;
		BitsPerSample = bitsPerSample;
	}

	public static bool TryParse(ReadOnlySpan<byte> data, out DlsWaveFormat format)
	{
		format = default;
		// WAVEFORMATEX base is 16 bytes.
		if (data.Length < 16) return false;

		ushort formatTag = BinaryPrimitives.ReadUInt16LittleEndian(data);
		ushort channels = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(2));
		uint samplesPerSec = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
		uint avgBytesPerSec = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(8));
		ushort blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(12));
		ushort bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(14));

		format = new DlsWaveFormat(formatTag, channels, samplesPerSec, avgBytesPerSec, blockAlign, bitsPerSample);
		return true;
	}
}
