using System;
using System.Runtime.InteropServices;

/// <summary>
/// A storable, zero-copy view of wave PCM bytes plus its format.
/// The underlying memory is owned by the <see cref="DlsFile"/> you parsed from.
/// </summary>
public readonly struct DlsPcmWave
{
	public DlsWaveFormat Format { get; }
	public ReadOnlyMemory<byte> Data { get; }

	public DlsPcmWave(DlsWaveFormat format, ReadOnlyMemory<byte> data)
	{
		Format = format;
		Data = data;
	}

	public ReadOnlySpan<byte> DataSpan => Data.Span;

	public bool IsPcm => Format.FormatTag == 1;

	public bool TryGetPcm16Samples(out ReadOnlySpan<short> samples)
	{
		samples = default;
		if (!IsPcm) return false;
		if (Format.BitsPerSample != 16) return false;
		if (!BitConverter.IsLittleEndian) return false;
		ReadOnlySpan<byte> bytes = Data.Span;
		if ((bytes.Length & 1) != 0) return false;
		samples = MemoryMarshal.Cast<byte, short>(bytes);
		return true;
	}

	public bool TryGetFrameCount(out int frames)
	{
		frames = default;
		ushort blockAlign = Format.BlockAlign;
		if (blockAlign == 0) return false;
		frames = Data.Length / blockAlign;
		return true;
	}
}
