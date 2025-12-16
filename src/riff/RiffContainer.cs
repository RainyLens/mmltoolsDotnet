using System;
using System.Buffers.Binary;

/// <summary>
/// Represents a RIFF-compatible container chunk (RIFF or LIST).
/// The instance is zero-copy and does not allocate.
/// </summary>
public readonly ref struct RiffContainer
{
    public readonly FourCC ContainerId; // e.g. "RIFF" or "LIST"
    public readonly FourCC TypeId;      // formType (RIFF) or listType (LIST)
    public readonly ReadOnlySpan<byte> Chunks; // child chunk sequence (excludes the typeId field)

    public RiffContainer(FourCC containerId, FourCC typeId, ReadOnlySpan<byte> chunks)
    {
        ContainerId = containerId;
        TypeId = typeId;
        Chunks = chunks;
    }

    public ChunkEnumerator GetEnumerator() => new(Chunks);

    public ChunkEnumerator GetResyncEnumerator() => new(Chunks, resyncOnError: true);

    /// <summary>
    /// Parses a RIFF file header at the beginning of <paramref name="data"/>.
    /// This is non-throwing and returns false on invalid/truncated input.
    /// </summary>
    public static bool TryParseRiff(ReadOnlySpan<byte> data, out RiffContainer riff)
    {
        riff = default;

        // RIFF header: 'RIFF' + size(u32 LE) + formType(4)
        if (data.Length < 12) return false;

        uint idValue = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint sizeU32 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));

        // Total chunk bytes includes 8-byte header.
        int totalBytes = 8 + unchecked((int)sizeU32);
        if (totalBytes < 12) return false;
        if ((uint)totalBytes > (uint)data.Length) return false;

        uint typeValue = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(8));

        // Child chunks start after formType.
        ReadOnlySpan<byte> children = data.Slice(12, totalBytes - 12);
        riff = new RiffContainer(new FourCC(idValue), new FourCC(typeValue), children);
        return true;
    }

    /// <summary>
    /// Parses a LIST container from an existing chunk.
    /// This is non-throwing and returns false on invalid/truncated input.
    /// </summary>
    public static bool TryParseList(in ChunkInfo listChunk, out RiffContainer list)
    {
        list = default;
        if (listChunk.Data.Length < 4) return false;

        uint typeValue = BinaryPrimitives.ReadUInt32LittleEndian(listChunk.Data);
        ReadOnlySpan<byte> children = listChunk.Data.Slice(4);
        list = new RiffContainer(listChunk.Id, new FourCC(typeValue), children);
        return true;
    }

    /// <summary>
    /// Throwing variant for RIFF header parsing.
    /// </summary>
    public static RiffContainer ParseRiff(ReadOnlySpan<byte> data)
    {
        if (!TryParseRiff(data, out RiffContainer riff))
        {
            ThrowHelper.ThrowInvalidDataException("Invalid or truncated RIFF header.");
        }
        return riff;
    }

    /// <summary>
    /// Throwing variant for LIST parsing.
    /// </summary>
    public static RiffContainer ParseList(in ChunkInfo listChunk)
    {
        if (!TryParseList(in listChunk, out RiffContainer list))
        {
            ThrowHelper.ThrowInvalidDataException("Invalid or truncated LIST chunk.");
        }
        return list;
    }
}
