using System;
using System.Buffers.Binary;

/// <summary>
/// DLS (Downloadable Sounds) RIFF container reader.
/// Holds the underlying bytes and an index over the root-level chunk sequence.
/// </summary>
public sealed class DlsFile
{
	private readonly ReadOnlyMemory<byte> _fileData;
	private readonly ReadOnlyMemory<byte> _rootChunkSequence;

	public FourCC FormType { get; }

	public RiffChunkIndex RootIndex { get; }

	private DlsFile(ReadOnlyMemory<byte> fileData, ReadOnlyMemory<byte> rootChunkSequence, FourCC formType, RiffChunkIndex rootIndex)
	{
		_fileData = fileData;
		_rootChunkSequence = rootChunkSequence;
		FormType = formType;
		RootIndex = rootIndex;
	}

	public ReadOnlyMemory<byte> FileData => _fileData;

	public ReadOnlyMemory<byte> RootChunkSequence => _rootChunkSequence;

	public static bool TryParse(ReadOnlyMemory<byte> fileData, out DlsFile dls, bool resyncOnError = false)
	{
		dls = null!;

		ReadOnlySpan<byte> span = fileData.Span;
		if (span.Length < 12) return false;

		uint containerId = BinaryPrimitives.ReadUInt32LittleEndian(span);
		if (containerId != Consts.RIFF.Value) return false;

		uint sizeU32 = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(4));
		int totalBytes = 8 + unchecked((int)sizeU32);
		if (totalBytes < 12) return false;
		if ((uint)totalBytes > (uint)span.Length) return false;

		uint formTypeValue = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8));
		var formType = new FourCC(formTypeValue);
		if (formType != DlsConsts.DLS) return false;

		ReadOnlyMemory<byte> rootChunkSequence = fileData.Slice(12, totalBytes - 12);
		RiffChunkIndex rootIndex = RiffChunkIndex.Scan(rootChunkSequence, resyncOnError: resyncOnError);

		dls = new DlsFile(fileData, rootChunkSequence, formType, rootIndex);
		return true;
	}

	public static DlsFile Parse(ReadOnlyMemory<byte> fileData, bool resyncOnError = false)
	{
		if (!TryParse(fileData, out DlsFile dls, resyncOnError: resyncOnError))
		{
			ThrowHelper.ThrowInvalidDataException("Invalid or unsupported DLS file.");
		}
		return dls;
	}

	public RiffChunkIndex.ChunkEnumerator EnumerateRootChunks() => RootIndex.EnumerateChunks();

	public RiffChunkIndex.ByIdChunkEnumerator EnumerateRootById(FourCC id) => RootIndex.EnumerateById(id);

	public bool TryGetFirst(FourCC id, out ChunkInfo chunk) => RootIndex.TryGetFirst(id, out chunk);

	public bool TryGet(RiffChunkKey key, out ChunkInfo chunk) => RootIndex.TryGet(key, out chunk);

	public bool TryGetRootList(FourCC listType, out RiffContainer list)
	{
		foreach (var rootList in EnumerateRootLists())
		{
			if (rootList.TypeId != listType) continue;
			list = rootList;
			return true;
		}

		list = default;
		return false;
	}

	/// <summary>
	/// Gets the raw LIST payload memory (starts with 4-byte listType, followed by children chunk sequence).
	/// This is useful when you want to keep a storable reference (ReadOnlyMemory) without copying.
	/// </summary>
	public bool TryGetRootListPayloadMemory(FourCC listType, out ReadOnlyMemory<byte> payload)
	{
		ReadOnlySpan<byte> span = _rootChunkSequence.Span;
		foreach (var entry in RootIndex.Entries)
		{
			if (entry.Id != Consts.LIST.Value) continue;
			if (entry.Offset < 0 || entry.Offset > int.MaxValue) continue;

			int payloadOffset = (int)entry.PayloadOffset;
			int payloadSize = entry.Size;
			if (payloadSize < 4) continue;
			if ((uint)(payloadOffset + payloadSize) > (uint)span.Length) continue;

			ReadOnlyMemory<byte> candidate = _rootChunkSequence.Slice(payloadOffset, payloadSize);
			uint typeValue = BinaryPrimitives.ReadUInt32LittleEndian(candidate.Span);
			if (typeValue != listType.Value) continue;

			payload = candidate;
			return true;
		}

		payload = default;
		return false;
	}

	/// <summary>
	/// Gets the LIST children as a chunk sequence memory slice (does not include the 4-byte listType).
	/// </summary>
	public bool TryGetRootListChildrenMemory(FourCC listType, out ReadOnlyMemory<byte> children)
	{
		if (TryGetRootListPayloadMemory(listType, out ReadOnlyMemory<byte> payload) && payload.Length >= 4)
		{
			children = payload.Slice(4);
			return true;
		}

		children = default;
		return false;
	}

	/// <summary>
	/// Enumerates root-level LIST containers. This does not allocate and does not build a tree.
	/// Use <see cref="RiffContainer.TypeId"/> to branch by listType.
	/// </summary>
	public RootListEnumerator EnumerateRootLists() => new(RootIndex.EnumerateById(Consts.LIST));

	public ref struct RootListEnumerator
	{
		private RiffChunkIndex.ByIdChunkEnumerator _listChunks;
		private ChunkInfo _currentChunk;
		private FourCC _typeId;
		private ReadOnlySpan<byte> _children;

		internal RootListEnumerator(RiffChunkIndex.ByIdChunkEnumerator listChunks)
		{
			_listChunks = listChunks;
			_currentChunk = default;
			_typeId = default;
			_children = default;
		}

		public readonly RiffContainer Current => new(_currentChunk.Id, _typeId, _children);

		public bool MoveNext()
		{
			while (_listChunks.MoveNext())
			{
				_currentChunk = _listChunks.Current;
				ReadOnlySpan<byte> payload = _currentChunk.Data;
				if (payload.Length < 4) continue;

				uint typeValue = BinaryPrimitives.ReadUInt32LittleEndian(payload);
				_typeId = new FourCC(typeValue);
				_children = payload.Slice(4);
				return true;
			}
			return false;
		}

		public readonly RootListEnumerator GetEnumerator() => this;
	}
}
