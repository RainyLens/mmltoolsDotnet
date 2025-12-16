using System;
using System.Runtime.InteropServices;

/// <summary>
/// Cached float32 PCM for stable, fast mixing.
/// Samples are interleaved by channel: [L,R,L,R,...] for stereo.
/// </summary>
public sealed class CachedPcmFloatWave
{
	private readonly float[] _samples;

	public int SampleRate { get; }
	public int Channels { get; }
	public int FrameCount { get; }

	public ReadOnlyMemory<float> Samples => _samples;

	private CachedPcmFloatWave(int sampleRate, int channels, int frameCount, float[] samples)
	{
		SampleRate = sampleRate;
		Channels = channels;
		FrameCount = frameCount;
		_samples = samples;
	}

	public static bool TryCreate(DlsPcmWave source, out CachedPcmFloatWave wave)
	{
		wave = null!;

		if (!source.IsPcm) return false;
		if (source.Format.BitsPerSample != 16) return false;
		if (!BitConverter.IsLittleEndian) return false;

		int channels = source.Format.Channels;
		if (channels is not (1 or 2)) return false;

		ReadOnlySpan<byte> bytes = source.DataSpan;
		if ((bytes.Length & 1) != 0) return false;

		ReadOnlySpan<short> s16 = MemoryMarshal.Cast<byte, short>(bytes);
		if (s16.Length % channels != 0) return false;

		int frames = s16.Length / channels;
		float inv = 1.0f / 32768.0f;

		float[] dst = new float[s16.Length];
		for (int i = 0; i < s16.Length; i++)
		{
			dst[i] = s16[i] * inv;
		}

		wave = new CachedPcmFloatWave((int)source.Format.SamplesPerSec, channels, frames, dst);
		return true;
	}
}
