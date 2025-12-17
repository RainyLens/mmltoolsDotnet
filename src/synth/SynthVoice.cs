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

	// Simple envelope to avoid clicks on start/stop.
	public int AttackFrames;
	public int ReleaseFrames;
	public int AttackFrame;
	public int ReleaseFrame;
	public bool Releasing;
	public float EnvGain;
	public float ReleaseStartGain;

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
		AttackFrames = 0;
		ReleaseFrames = 0;
		AttackFrame = 0;
		ReleaseFrame = 0;
		Releasing = false;
		EnvGain = 1;
		ReleaseStartGain = 1;
	}

	public void BeginRelease()
	{
		if (!Active) return;
		if (Releasing) return;
		Releasing = true;
		ReleaseFrame = 0;
		// Capture the current envelope gain so we can fade smoothly even if
		// release begins during attack.
		ReleaseStartGain = EnvGain;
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

		int attackFrames = AttackFrames;
		int releaseFrames = ReleaseFrames;
		int attackFrame = AttackFrame;
		int releaseFrame = ReleaseFrame;
		bool releasing = Releasing;
		float envGain = EnvGain;
		float releaseStartGain = ReleaseStartGain;

		for (int f = 0; f < frames; f++)
		{
			// Update envelope gain per output frame.
			if (!releasing)
			{
				if (attackFrames > 0 && attackFrame < attackFrames)
				{
					// 0..1 ramp inclusive (first frame >0 to avoid complete silence)
					envGain = (attackFrame + 1) / (float)attackFrames;
					attackFrame++;
				}
				else
				{
					envGain = 1.0f;
				}
			}
			else
			{
				if (releaseFrames <= 0)
				{
					Active = false;
					break;
				}

				float t = releaseFrame / (float)releaseFrames;
				if (t >= 1.0f)
				{
					Active = false;
					break;
				}
				envGain = releaseStartGain * (1.0f - t);
				releaseFrame++;
			}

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
				float g = envGain;
				output[o] += s * gl * g;
				output[o + 1] += s * gr * g;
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
				float g = envGain;
				output[o] += l * gl * g;
				output[o + 1] += r * gr * g;
			}

			pos += step;
			if (LoopEnabled && pos >= loopEnd)
			{
				pos = loopStart + (pos - loopEnd);
			}
		}

		Position = pos;
		AttackFrame = attackFrame;
		ReleaseFrame = releaseFrame;
		Releasing = releasing;
		EnvGain = envGain;
		ReleaseStartGain = releaseStartGain;
	}
}
