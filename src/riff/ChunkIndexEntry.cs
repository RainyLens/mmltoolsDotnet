public readonly struct ChunkIndexEntry
{
    public readonly uint Id;
    public readonly long Offset;
    public readonly int Size;

    public ChunkIndexEntry(uint id, long offset, int size)
    {
        Id = id;
        Offset = offset;
        Size = size;
    }
}
