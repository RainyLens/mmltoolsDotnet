using System;
using System.Buffers.Binary;

public readonly struct DlsWaveSample
{
	public readonly ushort UnityNote;
	public readonly short FineTune;
	public readonly int Attenuation;
	public readonly uint Options;
	public readonly uint LoopCount;
	public readonly bool HasLoop0;
	public readonly DlsSampleLoop Loop0;

	public DlsWaveSample(ushort unityNote, short fineTune, int attenuation, uint options, uint loopCount, bool hasLoop0, DlsSampleLoop loop0)
	{
		UnityNote = unityNote;
		FineTune = fineTune;
		Attenuation = attenuation;
		Options = options;
		LoopCount = loopCount;
		HasLoop0 = hasLoop0;
		Loop0 = loop0;
	}

	public static bool TryParse(ReadOnlySpan<byte> data, out DlsWaveSample wsmp)
	{
		wsmp = default;

		// WSMPL base is typically 20 bytes:
		// cbSize(u32) + usUnityNote(u16) + sFineTune(i16) + lAttenuation(i32) + fulOptions(u32) + cSampleLoops(u32)
		if (data.Length < 20) return false;

		// uint cbSize = BinaryPrimitives.ReadUInt32LittleEndian(data);
		ushort unityNote = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(4));
		short fineTune = unchecked((short)BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6)));
		int attenuation = unchecked((int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(8)));
		uint options = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(12));
		uint loopCount = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(16));

		bool hasLoop0 = false;
		DlsSampleLoop loop0 = default;
		if (loopCount != 0 && data.Length >= 20 + 16)
		{
			hasLoop0 = DlsSampleLoop.TryParse(data.Slice(20), out loop0);
		}

		wsmp = new DlsWaveSample(unityNote, fineTune, attenuation, options, loopCount, hasLoop0, loop0);
		return true;
	}
}
