using System;

public struct SynthVoice
{
	public bool Active;
	public CachedPcmFloatWave? Wave;

	public double Position;
	public double Step;

	public int LoopStartFrame;
	public int LoopEndFrame;
	public bool LoopEnabled;

	public float GainLeft;
	public float GainRight;

	public void Reset()
	{
		Active = false;
		Wave = null;
		Position = 0;
		Step = 0;
		LoopStartFrame = 0;
		LoopEndFrame = 0;
		LoopEnabled = false;
		GainLeft = 1;
		GainRight = 1;
	}

	public void MixIntoStereoInterleaved(Span<float> output, int frames)
	{
		var wave = Wave;
		if (!Active || wave is null) return;
		if ((uint)frames > (uint)(output.Length / 2))
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frames));
		}

		ReadOnlySpan<float> src = wave.Samples.Span;
		int channels = wave.Channels;
		int frameCount = wave.FrameCount;
		if (frameCount <= 1)
		{
			Active = false;
			return;
		}

		int loopStart = LoopStartFrame;
		int loopEnd = LoopEndFrame;
		if (LoopEnabled)
		{
			if ((uint)loopStart >= (uint)frameCount) LoopEnabled = false;
			else if ((uint)loopEnd > (uint)frameCount) loopEnd = frameCount;
			else if (loopEnd <= loopStart) LoopEnabled = false;
		}

		float gl = GainLeft;
		float gr = GainRight;
		double pos = Position;
		double step = Step;

		for (int f = 0; f < frames; f++)
		{
			int i0 = (int)pos;
			if ((uint)i0 >= (uint)(frameCount - 1))
			{
				if (LoopEnabled)
				{
					i0 = loopStart;
					pos = loopStart;
				}
				else
				{
					Active = false;
					break;
				}
			}

			double frac = pos - i0;
			int i1 = i0 + 1;
			if (LoopEnabled && i1 >= loopEnd) i1 = loopStart;

			if (channels == 1)
			{
				float s0 = src[i0];
				float s1 = src[i1];
				float s = (float)(s0 + (s1 - s0) * frac);
				int o = f * 2;
				output[o] += s * gl;
				output[o + 1] += s * gr;
			}
			else
			{
				int b0 = i0 * 2;
				int b1 = i1 * 2;
				float l0 = src[b0];
				float r0 = src[b0 + 1];
				float l1 = src[b1];
				float r1 = src[b1 + 1];
				float l = (float)(l0 + (l1 - l0) * frac);
				float r = (float)(r0 + (r1 - r0) * frac);
				int o = f * 2;
				output[o] += l * gl;
				output[o + 1] += r * gr;
			}

			pos += step;
			if (LoopEnabled && pos >= loopEnd)
			{
				pos = loopStart + (pos - loopEnd);
			}
		}

		Position = pos;
	}
}
