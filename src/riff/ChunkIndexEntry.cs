public readonly struct ChunkIndexEntry
{
    public readonly uint Id;
    /// <summary>
    /// Chunk header start offset (points to the 4-byte id field).
    /// </summary>
    public readonly long Offset;
    public readonly int Size;

    public ChunkIndexEntry(uint id, long offset, int size)
    {
        Id = id;
        Offset = offset;
        Size = size;
    }

    public long HeaderOffset => Offset;

    public long PayloadOffset => Offset + 8;
}
