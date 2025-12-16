public ref struct RiffReader
{
    private ReadOnlySpan<byte> _data;

    public RiffReader(ReadOnlySpan<byte> data) => _data = data;

    public readonly ChunkEnumerator GetEnumerator() => new(_data);

    public readonly ChunkEnumerator GetResyncEnumerator() => new(_data, resyncOnError: true);
}
