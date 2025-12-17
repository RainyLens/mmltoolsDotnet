using System;
using System.Buffers.Binary;

public static class DlsInstrument
{
	public static bool TryGetHeader(RiffContainer insContainer, out DlsInstrumentHeader header)
	{
		header = default;
		foreach (var chunk in insContainer.GetResyncEnumerator())
		{
			if (chunk.Id != "insh") continue;
			return DlsInstrumentHeader.TryParse(chunk.Data, out header);
		}
		return false;
	}

	public static bool TryGetName(RiffContainer insContainer, out string name)
		=> DlsRiffInfo.TryGetInfoStringAscii(insContainer, "INAM", out name);

	public static bool TryGetEg1ReleaseTimeCents(RiffContainer insContainer, out int timecents)
	{
		timecents = 0;
		foreach (var chunk in insContainer.GetResyncEnumerator())
		{
			if (chunk.Id != Consts.LIST) continue;
			if (!RiffContainer.TryParseList(in chunk, out var list)) continue;
			if (list.TypeId != "lart") continue;

			foreach (var c in list.GetResyncEnumerator())
			{
				if (c.Id != "art1") continue;
				return DlsArticulation.TryGetEg1ReleaseTimeCents(c.Data, out timecents);
			}
		}
		return false;
	}

	public static RegionEnumerator EnumerateRegions(RiffContainer insContainer) => new(insContainer);

	public ref struct RegionEnumerator
	{
		private ChunkEnumerator _insChunks;
		private ChunkEnumerator _lrgnChunks;
		private bool _haveLrgn;

		private ChunkInfo _currentChunk;
		private FourCC _currentTypeId;
		private ReadOnlySpan<byte> _currentChildren;

		internal RegionEnumerator(RiffContainer insContainer)
		{
			_insChunks = insContainer.GetResyncEnumerator();
			_lrgnChunks = default;
			_haveLrgn = false;
			_currentChunk = default;
			_currentTypeId = default;
			_currentChildren = default;
		}

		public readonly RiffContainer Current => new(_currentChunk.Id, _currentTypeId, _currentChildren);

		public bool MoveNext()
		{
			if (!_haveLrgn)
			{
				while (_insChunks.MoveNext())
				{
					var chunk = _insChunks.Current;
					if (chunk.Id != Consts.LIST) continue;
					ReadOnlySpan<byte> payload = chunk.Data;
					if (payload.Length < 4) continue;

					uint typeValue = BinaryPrimitives.ReadUInt32LittleEndian(payload);
					var typeId = new FourCC(typeValue);
					if (typeId != "lrgn") continue;

					_lrgnChunks = new ChunkEnumerator(payload.Slice(4), resyncOnError: true);
					_haveLrgn = true;
					break;
				}

				if (!_haveLrgn) return false;
			}

			while (_lrgnChunks.MoveNext())
			{
				_currentChunk = _lrgnChunks.Current;
				ReadOnlySpan<byte> payload = _currentChunk.Data;
				if (_currentChunk.Id != Consts.LIST) continue;
				if (payload.Length < 4) continue;

				uint typeValue = BinaryPrimitives.ReadUInt32LittleEndian(payload);
				var typeId = new FourCC(typeValue);
				if (typeId != "rgn " && typeId != "rgn2") continue;

				_currentTypeId = typeId;
				_currentChildren = payload.Slice(4);
				return true;
			}

			return false;
		}

		public readonly RegionEnumerator GetEnumerator() => this;
	}
}
