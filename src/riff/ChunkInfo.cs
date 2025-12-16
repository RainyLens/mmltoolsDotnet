public readonly ref struct ChunkInfo
{
    public readonly FourCC Id;
    public readonly ReadOnlySpan<byte> Data;
    public ChunkInfo(FourCC id, ReadOnlySpan<byte> data) { Id = id; Data = data; }
}
