using System;
using System.Buffers.Binary;

/// <summary>
/// Enumerates a RIFF chunk sequence over <see cref="ReadOnlyMemory{T}"/>.
/// Payload is returned as <see cref="ReadOnlyMemory{T}"/> so it can be held/passed around without copying.
/// </summary>
public ref struct ChunkMemoryEnumerator
{
	private readonly ReadOnlyMemory<byte> _data;
	private int _offset;
	private readonly bool _resyncOnError;

	public ChunkMemoryInfo Current { get; private set; }

	public ChunkMemoryEnumerator(ReadOnlyMemory<byte> data, bool resyncOnError = false)
	{
		_data = data;
		_offset = 0;
		_resyncOnError = resyncOnError;
		Current = default;
	}

	public bool MoveNext()
	{
		ReadOnlySpan<byte> span = _data.Span;

		while (true)
		{
			if ((uint)(span.Length - _offset) < 8u) return false;

			if (TryReadChunk(span.Slice(_offset), out FourCC id, out int payloadSize, out int nextOffset))
			{
				int headerOffset = _offset;
				int payloadOffset = headerOffset + 8;

				Current = new ChunkMemoryInfo(id, _data.Slice(payloadOffset, payloadSize), headerOffset);
				_offset += nextOffset;
				return true;
			}

			if (!_resyncOnError) return false;
			_offset += 1;
		}
	}

	public readonly ChunkMemoryEnumerator GetEnumerator() => this;

	private static bool TryReadChunk(ReadOnlySpan<byte> data, out FourCC id, out int payloadSize, out int nextOffset)
	{
		id = default;
		payloadSize = default;
		nextOffset = default;

		if (data.Length < 8) return false;

		uint idValue = BinaryPrimitives.ReadUInt32LittleEndian(data);
		uint sizeU32 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));

		if (!IsLikelyFourCC(idValue)) return false;

		payloadSize = unchecked((int)sizeU32);
		if (payloadSize < 0) return false;

		int paddedPayloadSize = payloadSize + ((payloadSize & 1) != 0 ? 1 : 0);
		nextOffset = 8 + paddedPayloadSize;
		if ((uint)nextOffset > (uint)data.Length) return false;

		id = new FourCC(idValue);
		return true;
	}

	private static bool IsLikelyFourCC(uint value)
	{
		byte b0 = (byte)(value & 0xFF);
		byte b1 = (byte)((value >> 8) & 0xFF);
		byte b2 = (byte)((value >> 16) & 0xFF);
		byte b3 = (byte)((value >> 24) & 0xFF);
		return IsPrintableAscii(b0) && IsPrintableAscii(b1) && IsPrintableAscii(b2) && IsPrintableAscii(b3);
	}

	private static bool IsPrintableAscii(byte b) => b >= 0x20 && b <= 0x7E;
}
