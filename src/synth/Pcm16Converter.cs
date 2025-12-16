using System;

public static class Pcm16Converter
{
	public static void FloatStereoInterleavedToPcm16(ReadOnlySpan<float> src, Span<short> dst)
	{
		if (src.Length != dst.Length)
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(dst));
		}

		for (int i = 0; i < src.Length; i++)
		{
			float x = src[i];
			if (x > 1.0f) x = 1.0f;
			else if (x < -1.0f) x = -1.0f;

			// Map [-1, 1) to [-32768, 32767].
			int s = (int)MathF.Round(x * 32767.0f);
			if (s > short.MaxValue) s = short.MaxValue;
			else if (s < short.MinValue) s = short.MinValue;
			dst[i] = (short)s;
		}
	}
}
