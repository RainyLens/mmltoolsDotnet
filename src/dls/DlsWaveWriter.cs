using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;

public static class DlsWaveWriter
{
	public static bool TryWriteWaveFile(RiffContainer waveContainer, Stream destination)
	{
		if (!DlsWave.TryGetChunkData(waveContainer, "fmt ", out ReadOnlySpan<byte> fmt)) return false;
		if (!DlsWave.TryGetChunkData(waveContainer, "data", out ReadOnlySpan<byte> data)) return false;

		uint fmtSize = (uint)fmt.Length;
		uint dataSize = (uint)data.Length;
		uint fmtPad = (fmtSize & 1) != 0 ? 1u : 0u;
		uint dataPad = (dataSize & 1) != 0 ? 1u : 0u;

		// RIFF size excludes the leading 'RIFF' + size field (8 bytes) and includes everything after.
		ulong riffSize = 4UL // 'WAVE'
			+ 8UL + fmtSize + fmtPad
			+ 8UL + dataSize + dataPad;

		if (riffSize > uint.MaxValue) return false;

		WriteFourCC(destination, "RIFF");
		WriteU32(destination, (uint)riffSize);
		WriteFourCC(destination, "WAVE");

		WriteFourCC(destination, "fmt ");
		WriteU32(destination, fmtSize);
		destination.Write(fmt);
		if (fmtPad != 0) destination.WriteByte(0);

		WriteFourCC(destination, "data");
		WriteU32(destination, dataSize);
		destination.Write(data);
		if (dataPad != 0) destination.WriteByte(0);

		return true;
	}

	public static void WriteWaveFile(RiffContainer waveContainer, Stream destination)
	{
		if (!TryWriteWaveFile(waveContainer, destination))
		{
			ThrowHelper.ThrowInvalidDataException("Wave container is missing required fmt/data chunks, or is too large.");
		}
	}

	private static void WriteU32(Stream destination, uint value)
	{
		Span<byte> tmp = stackalloc byte[4];
		BinaryPrimitives.WriteUInt32LittleEndian(tmp, value);
		destination.Write(tmp);
	}

	private static void WriteFourCC(Stream destination, FourCC id)
	{
		Span<byte> tmp = stackalloc byte[4];
		uint value = id.Value;
		MemoryMarshal.Write(tmp, in value);
		if (!BitConverter.IsLittleEndian)
		{
			tmp.Reverse();
		}
		destination.Write(tmp);
	}
}
