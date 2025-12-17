using System;

public static class Pcm16Converter
{
	public static void FloatStereoInterleavedToPcm16(ReadOnlySpan<float> src, Span<short> dst)
		=> FloatStereoInterleavedToPcm16(src, dst, gain: 1.0f, softClip: false);

	public static void FloatStereoInterleavedToPcm16(ReadOnlySpan<float> src, Span<short> dst, float gain, bool softClip)
	{
		if (src.Length != dst.Length)
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(dst));
		}

		if (!float.IsFinite(gain) || gain < 0)
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(gain));
		}

		for (int i = 0; i < src.Length; i++)
		{
			float x = src[i] * gain;
			if (softClip)
			{
				x = SoftClipTanhLike(x);
			}
			else
			{
				if (x > 1.0f) x = 1.0f;
				else if (x < -1.0f) x = -1.0f;
			}

			// Map [-1, 1) to [-32768, 32767].
			int s = (int)MathF.Round(x * 32767.0f);
			if (s > short.MaxValue) s = short.MaxValue;
			else if (s < short.MinValue) s = short.MinValue;
			dst[i] = (short)s;
		}
	}

	private static float SoftClipTanhLike(float x)
	{
		// Smooth saturator to avoid harsh hard-clipping.
		// IMPORTANT: Must be continuous (no threshold jump), otherwise it produces crackling.
		// tanh keeps output in (-1,1) and is smooth everywhere.
		return MathF.Tanh(x);
	}
}
