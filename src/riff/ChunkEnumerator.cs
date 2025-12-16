using System.Buffers.Binary;

public ref struct ChunkEnumerator
{
    private ReadOnlySpan<byte> _remaining;
    private readonly bool _resyncOnError;
    
    // 현재 청크 (반환값)
    public ChunkInfo Current { get; private set; }

    public ChunkEnumerator(ReadOnlySpan<byte> data, bool resyncOnError = false)
    {
        _remaining = data;
        _resyncOnError = resyncOnError;
        Current = default;
    }

    public bool MoveNext()
    {
        // 기본(Strict): 실패하면 열거 종료
        // Resync: 실패한 바이트를 건너뛰며 유효한 헤더를 다시 찾음
        while (true)
        {
            if (_remaining.Length < 8) return false; // 헤더보다 작으면 종료

            if (TryReadChunk(_remaining, out FourCC id, out ReadOnlySpan<byte> payload, out int nextOffset))
            {
                Current = new ChunkInfo(id, payload);
                _remaining = _remaining.Slice(nextOffset);
                return true;
            }

            if (!_resyncOnError) return false;

            // 재동기화: 1바이트씩 이동하며 다음 후보 헤더를 찾음
            _remaining = _remaining.Slice(1);
        }
    }

    public readonly ChunkEnumerator GetEnumerator() => this;

    private static bool TryReadChunk(
        ReadOnlySpan<byte> data,
        out FourCC id,
        out ReadOnlySpan<byte> payload,
        out int nextOffset)
    {
        id = default;
        payload = default;
        nextOffset = default;

        if (data.Length < 8) return false;

        // RIFF는 little-endian 규격
        uint idValue = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint sizeU32 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));

        // FourCC는 보통 ASCII printable(공백 포함). 재동기화에서 오탐을 줄이기 위한 가벼운 필터.
        if (!IsLikelyFourCC(idValue)) return false;

        int payloadSize = unchecked((int)sizeU32);
        if (payloadSize < 0) return false;

        int paddedPayloadSize = payloadSize + ((payloadSize & 1) != 0 ? 1 : 0);
        nextOffset = 8 + paddedPayloadSize;
        if ((uint)nextOffset > (uint)data.Length) return false;

        payload = data.Slice(8, payloadSize);
        id = new FourCC(idValue);
        return true;
    }

    private static bool IsLikelyFourCC(uint value)
    {
        // little-endian value의 각 바이트가 0x20..0x7E(가시 ASCII)인지 검사
        // (RIFF chunk id는 일반적으로 이 범위이며, resync 스캔의 오탐을 크게 줄임)
        byte b0 = (byte)(value & 0xFF);
        byte b1 = (byte)((value >> 8) & 0xFF);
        byte b2 = (byte)((value >> 16) & 0xFF);
        byte b3 = (byte)((value >> 24) & 0xFF);
        return IsPrintableAscii(b0) && IsPrintableAscii(b1) && IsPrintableAscii(b2) && IsPrintableAscii(b3);
    }

    private static bool IsPrintableAscii(byte b) => b >= 0x20 && b <= 0x7E;
}
