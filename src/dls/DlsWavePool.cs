using System;
using System.Buffers.Binary;

public static class DlsWavePool
{
	public static bool TryGetWavePool(DlsFile dls, out RiffContainer wvpl)
		=> dls.TryGetRootList("wvpl", out wvpl);

	public static bool TryGetWavePcmByIndex(DlsFile dls, uint waveIndex, out DlsPcmWave wave)
	{
		wave = default;
		if (!dls.TryGetRootListChildrenMemory("wvpl", out ReadOnlyMemory<byte> wvplChildren)) return false;

		uint i = 0;
		foreach (var chunk in new ChunkMemoryEnumerator(wvplChildren, resyncOnError: true))
		{
			if (chunk.Id != Consts.LIST) continue;
			ReadOnlyMemory<byte> payload = chunk.Data;
			if (payload.Length < 4) continue;

			uint typeValue = BinaryPrimitives.ReadUInt32LittleEndian(payload.Span);
			if (typeValue != ((FourCC)"wave").Value) continue;

			if (i != waveIndex)
			{
				i++;
				continue;
			}

			ReadOnlyMemory<byte> waveChildren = payload.Slice(4);
			ReadOnlyMemory<byte> fmtMem = default;
			ReadOnlyMemory<byte> dataMem = default;

			foreach (var wchunk in new ChunkMemoryEnumerator(waveChildren, resyncOnError: true))
			{
				if (wchunk.Id == "fmt ") fmtMem = wchunk.Data;
				else if (wchunk.Id == "data") dataMem = wchunk.Data;
			}

			if (fmtMem.IsEmpty || dataMem.IsEmpty) return false;
			if (!DlsWaveFormat.TryParse(fmtMem.Span, out var format)) return false;
			wave = new DlsPcmWave(format, dataMem);
			return true;
		}

		return false;
	}

	public static WaveEnumerator EnumerateWaves(RiffContainer wvpl) => new(wvpl);

	public static bool TryGetWaveByIndex(RiffContainer wvpl, uint waveIndex, out RiffContainer wave)
	{
		wave = default;
		uint i = 0;
		foreach (var w in EnumerateWaves(wvpl))
		{
			if (i == waveIndex)
			{
				wave = w;
				return true;
			}
			i++;
		}
		return false;
	}

	public ref struct WaveEnumerator
	{
		private ChunkEnumerator _chunks;
		private ChunkInfo _currentChunk;
		private FourCC _typeId;
		private ReadOnlySpan<byte> _children;

		internal WaveEnumerator(RiffContainer wvpl)
		{
			_chunks = wvpl.GetResyncEnumerator();
			_currentChunk = default;
			_typeId = default;
			_children = default;
		}

		public readonly RiffContainer Current => new(_currentChunk.Id, _typeId, _children);

		public bool MoveNext()
		{
			while (_chunks.MoveNext())
			{
				_currentChunk = _chunks.Current;
				if (_currentChunk.Id != Consts.LIST) continue;

				ReadOnlySpan<byte> payload = _currentChunk.Data;
				if (payload.Length < 4) continue;
				uint typeValue = BinaryPrimitives.ReadUInt32LittleEndian(payload);
				_typeId = new FourCC(typeValue);
				if (_typeId != "wave") continue;

				_children = payload.Slice(4);
				return true;
			}

			return false;
		}

		public readonly WaveEnumerator GetEnumerator() => this;
	}
}
