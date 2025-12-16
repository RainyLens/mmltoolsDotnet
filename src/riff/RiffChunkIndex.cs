using System;
using System.Buffers.Binary;
using System.Collections.Generic;

/// <summary>
/// Scans a RIFF chunk sequence once and caches offsets/sizes for fast lookups.
/// Stores only metadata (id/offset/size); payload is always zero-copy sliced from the original buffer.
/// </summary>
public sealed class RiffChunkIndex
{
    private readonly ReadOnlyMemory<byte> _data;
    private readonly ChunkIndexEntry[] _entries;
    private readonly Dictionary<uint, List<int>> _byId;
    private readonly Dictionary<long, int> _byHeaderOffset;

    private RiffChunkIndex(
        ReadOnlyMemory<byte> data,
        ChunkIndexEntry[] entries,
        Dictionary<uint, List<int>> byId,
        Dictionary<long, int> byHeaderOffset)
    {
        _data = data;
        _entries = entries;
        _byId = byId;
        _byHeaderOffset = byHeaderOffset;
    }

    public ReadOnlySpan<ChunkIndexEntry> Entries => _entries;

    public int Count => _entries.Length;

    public static RiffChunkIndex Scan(ReadOnlyMemory<byte> data, bool resyncOnError = false)
    {
        ReadOnlySpan<byte> span = data.Span;
        var entries = new List<ChunkIndexEntry>(capacity: Math.Max(4, span.Length / 32));
        var byId = new Dictionary<uint, List<int>>();
        var byHeaderOffset = new Dictionary<long, int>();

        int offset = 0;
        while (true)
        {
            if ((uint)(span.Length - offset) < 8u) break;

            if (TryReadHeader(span.Slice(offset), out uint idValue, out int payloadSize, out int nextOffset))
            {
                long headerOffset = offset;

                // Store payload offset/size for quick slicing.
                var entry = new ChunkIndexEntry(idValue, headerOffset, payloadSize);
                int index = entries.Count;
                entries.Add(entry);

                // headerOffset는 한 스캔 내에서 유일(중복 시 손상 데이터로 간주하고 첫 항목 유지)
                if (!byHeaderOffset.ContainsKey(headerOffset))
                {
                    byHeaderOffset.Add(headerOffset, index);
                }

                if (!byId.TryGetValue(idValue, out List<int>? list))
                {
                    list = new List<int>(1);
                    byId.Add(idValue, list);
                }
                list.Add(index);

                offset += nextOffset;
                continue;
            }

            if (!resyncOnError) break;
            offset += 1;
        }

        return new RiffChunkIndex(data, entries.ToArray(), byId, byHeaderOffset);
    }

    public bool TryGetFirst(FourCC id, out ChunkInfo chunk)
    {
        if (!TryGetFirstIndex(id, out ChunkIndexEntry entry))
        {
            chunk = default;
            return false;
        }

        ReadOnlySpan<byte> span = _data.Span;

        if (entry.Offset < 0 || entry.Offset > int.MaxValue)
        {
            chunk = default;
            return false;
        }

        int headerOffset = (int)entry.Offset;
        int payloadOffset = headerOffset + 8;
        int payloadSize = entry.Size;

        if (payloadSize < 0 || (uint)(payloadOffset + payloadSize) > (uint)span.Length)
        {
            chunk = default;
            return false;
        }

        chunk = new ChunkInfo(new FourCC(entry.Id), span.Slice(payloadOffset, payloadSize));
        return true;
    }

    public bool TryGet(RiffChunkKey key, out ChunkInfo chunk)
    {
        if (_byHeaderOffset.TryGetValue(key.HeaderOffset, out int index))
        {
            ChunkIndexEntry entry = _entries[index];
            if (entry.Id != key.Id)
            {
                chunk = default;
                return false;
            }

            ReadOnlySpan<byte> span = _data.Span;

            if (entry.Offset < 0 || entry.Offset > int.MaxValue)
            {
                chunk = default;
                return false;
            }

            int headerOffset = (int)entry.Offset;
            int payloadOffset = headerOffset + 8;
            int payloadSize = entry.Size;

            if (payloadSize < 0 || (uint)(payloadOffset + payloadSize) > (uint)span.Length)
            {
                chunk = default;
                return false;
            }

            chunk = new ChunkInfo(new FourCC(entry.Id), span.Slice(payloadOffset, payloadSize));
            return true;
        }

        chunk = default;
        return false;
    }

    public bool TryGetFirstIndex(FourCC id, out ChunkIndexEntry entry)
    {
        if (_byId.TryGetValue(id.Value, out List<int>? indices) && indices.Count > 0)
        {
            entry = _entries[indices[0]];
            return true;
        }

        entry = default;
        return false;
    }

    /// <summary>전체 엔트리(메타데이터) 열거: 할당 없음.</summary>
    public EntryEnumerator EnumerateEntries() => new(_entries);

    /// <summary>전체 chunk(ChunkInfo) 열거: 할당 없음, payload는 zero-copy.</summary>
    public ChunkEnumerator EnumerateChunks() => new(_data, _entries);

    /// <summary>전체 chunk key 열거: 할당 없음.</summary>
    public KeyEnumerator EnumerateKeys() => new(_entries);

    /// <summary>특정 ID의 chunk(ChunkInfo) 열거: 할당 없음, payload는 zero-copy.</summary>
    public ByIdChunkEnumerator EnumerateById(FourCC id)
    {
        _byId.TryGetValue(id.Value, out List<int>? indices);
        return new ByIdChunkEnumerator(_data, _entries, indices);
    }

    private static bool TryReadHeader(ReadOnlySpan<byte> data, out uint idValue, out int payloadSize, out int nextOffset)
    {
        idValue = default;
        payloadSize = default;
        nextOffset = default;

        if (data.Length < 8) return false;

        // RIFF is little-endian.
        idValue = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint sizeU32 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));

        if (!IsLikelyFourCC(idValue)) return false;

        payloadSize = unchecked((int)sizeU32);
        if (payloadSize < 0) return false;

        int paddedPayloadSize = payloadSize + ((payloadSize & 1) != 0 ? 1 : 0);
        nextOffset = 8 + paddedPayloadSize;
        if ((uint)nextOffset > (uint)data.Length) return false;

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

    public struct EntryEnumerator
    {
        private readonly ChunkIndexEntry[] _entries;
        private int _index;

        internal EntryEnumerator(ChunkIndexEntry[] entries)
        {
            _entries = entries;
            _index = -1;
        }

        public readonly ChunkIndexEntry Current => _entries[_index];

        public bool MoveNext()
        {
            int next = _index + 1;
            if ((uint)next >= (uint)_entries.Length) return false;
            _index = next;
            return true;
        }

        public readonly EntryEnumerator GetEnumerator() => this;
    }

    public struct ChunkEnumerator
    {
        private readonly ReadOnlyMemory<byte> _data;
        private readonly ChunkIndexEntry[] _entries;
        private int _index;

        internal ChunkEnumerator(ReadOnlyMemory<byte> data, ChunkIndexEntry[] entries)
        {
            _data = data;
            _entries = entries;
            _index = -1;
        }

        public readonly ChunkInfo Current
        {
            get
            {
                ChunkIndexEntry entry = _entries[_index];
                ReadOnlySpan<byte> span = _data.Span;

                int payloadOffset = (int)entry.Offset + 8;
                int payloadSize = entry.Size;
                return new ChunkInfo(new FourCC(entry.Id), span.Slice(payloadOffset, payloadSize));
            }
        }

        public bool MoveNext()
        {
            ReadOnlySpan<byte> span = _data.Span;

            while (true)
            {
                int next = _index + 1;
                if ((uint)next >= (uint)_entries.Length) return false;
                _index = next;

                ChunkIndexEntry entry = _entries[_index];
                if (entry.Offset < 0 || entry.Offset > int.MaxValue) continue;

                int payloadOffset = (int)entry.Offset + 8;
                int payloadSize = entry.Size;
                if (payloadSize < 0 || (uint)(payloadOffset + payloadSize) > (uint)span.Length) continue;

                return true;
            }
        }

        public readonly ChunkEnumerator GetEnumerator() => this;
    }

    public struct KeyEnumerator
    {
        private readonly ChunkIndexEntry[] _entries;
        private int _index;

        internal KeyEnumerator(ChunkIndexEntry[] entries)
        {
            _entries = entries;
            _index = -1;
        }

        public readonly RiffChunkKey Current
        {
            get
            {
                ChunkIndexEntry entry = _entries[_index];
                return new RiffChunkKey(entry.Id, entry.Offset);
            }
        }

        public bool MoveNext()
        {
            int next = _index + 1;
            if ((uint)next >= (uint)_entries.Length) return false;
            _index = next;
            return true;
        }

        public readonly KeyEnumerator GetEnumerator() => this;
    }

    public struct ByIdChunkEnumerator
    {
        private readonly ReadOnlyMemory<byte> _data;
        private readonly ChunkIndexEntry[] _entries;
        private readonly List<int>? _indices;
        private int _pos;
        private int _entryIndex;

        internal ByIdChunkEnumerator(ReadOnlyMemory<byte> data, ChunkIndexEntry[] entries, List<int>? indices)
        {
            _data = data;
            _entries = entries;
            _indices = indices;
            _pos = -1;
            _entryIndex = -1;
        }

        public readonly ChunkInfo Current
        {
            get
            {
                ChunkIndexEntry entry = _entries[_entryIndex];
                ReadOnlySpan<byte> span = _data.Span;

                int payloadOffset = (int)entry.Offset + 8;
                int payloadSize = entry.Size;
                return new ChunkInfo(new FourCC(entry.Id), span.Slice(payloadOffset, payloadSize));
            }
        }

        public bool MoveNext()
        {
            if (_indices is null) return false;

            ReadOnlySpan<byte> span = _data.Span;

            while (true)
            {
                int nextPos = _pos + 1;
                if ((uint)nextPos >= (uint)_indices.Count) return false;
                _pos = nextPos;

                int idx = _indices[_pos];
                if ((uint)idx >= (uint)_entries.Length) continue;

                ChunkIndexEntry entry = _entries[idx];
                if (entry.Offset < 0 || entry.Offset > int.MaxValue) continue;

                int payloadOffset = (int)entry.Offset;
                int payloadSize = entry.Size;
                if (payloadSize < 0 || (uint)(payloadOffset + payloadSize) > (uint)span.Length) continue;

                _entryIndex = idx;
                return true;
            }
        }

        public readonly ByIdChunkEnumerator GetEnumerator() => this;
    }
}

/// <summary>
/// Chunk을 유일하게 식별하기 위한 키. (ID + header offset)
/// </summary>
public readonly struct RiffChunkKey : IEquatable<RiffChunkKey>
{
    public readonly uint Id;
    public readonly long HeaderOffset;

    public RiffChunkKey(uint id, long headerOffset)
    {
        Id = id;
        HeaderOffset = headerOffset;
    }

    public long PayloadOffset => HeaderOffset + 8;

    public static RiffChunkKey FromPayloadOffset(uint id, long payloadOffset) => new(id, payloadOffset - 8);

    public bool Equals(RiffChunkKey other) => Id == other.Id && HeaderOffset == other.HeaderOffset;

    public override bool Equals(object? obj) => obj is RiffChunkKey other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Id, HeaderOffset);

    public static bool operator ==(RiffChunkKey left, RiffChunkKey right) => left.Equals(right);

    public static bool operator !=(RiffChunkKey left, RiffChunkKey right) => !left.Equals(right);
}
