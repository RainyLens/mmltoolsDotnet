using System;

public sealed class SynthMixer
{
	private readonly SynthVoice[] _voices;
	private readonly int _defaultAttackFrames;
	private readonly int _defaultReleaseFrames;

	public int OutputSampleRate { get; }
	public int MaxVoices => _voices.Length;

	public int CountActiveVoices()
	{
		int n = 0;
		for (int i = 0; i < _voices.Length; i++)
		{
			if (_voices[i].Active) n++;
		}
		return n;
	}

	public SynthMixer(int outputSampleRate, int maxVoices)
	{
		if (outputSampleRate <= 0) ThrowHelper.ThrowArgumentOutOfRangeException(nameof(outputSampleRate));
		if (maxVoices <= 0) ThrowHelper.ThrowArgumentOutOfRangeException(nameof(maxVoices));
		OutputSampleRate = outputSampleRate;

		// Default envelope to reduce clicks while keeping sustain as long as possible.
		// Attack: very short; Release: short but noticeable to avoid hard cuts.
		_defaultAttackFrames = Math.Max(1, (int)Math.Round(OutputSampleRate * 0.002));  // ~2ms
		_defaultReleaseFrames = Math.Max(1, (int)Math.Round(OutputSampleRate * 0.015)); // ~15ms

		_voices = new SynthVoice[maxVoices];
		for (int i = 0; i < _voices.Length; i++) _voices[i].Reset();
	}

	public int StartVoice(
		CachedPcmFloatWave wave,
		float gainLeft = 1,
		float gainRight = 1,
		double pitchRatio = 1.0,
		int? attackFrames = null,
		int? releaseFrames = null)
	{
		for (int i = 0; i < _voices.Length; i++)
		{
			ref SynthVoice v = ref _voices[i];
			if (v.Active) continue;

			v.Active = true;
			v.Wave = wave;
			v.Position = 0;
			v.GainLeft = gainLeft;
			v.GainRight = gainRight;
			v.AttackFrames = attackFrames ?? _defaultAttackFrames;
			v.ReleaseFrames = releaseFrames ?? _defaultReleaseFrames;
			v.AttackFrame = 0;
			v.ReleaseFrame = 0;
			v.Releasing = false;
			v.EnvGain = 0.0f;
			v.ReleaseStartGain = 0.0f;
			v.LoopEnabled = false;
			v.LoopStartFrame = 0;
			v.LoopEndFrame = wave.FrameCount;

			// step: source frames to advance per output frame
			v.Step = (wave.SampleRate / (double)OutputSampleRate) * pitchRatio;
			if (v.Step <= 0)
			{
				v.Reset();
				return -1;
			}

			return i;
		}

		return -1;
	}

	public void StopVoice(int voiceId)
	{
		if ((uint)voiceId >= (uint)_voices.Length) return;
		_voices[voiceId].Reset();
	}

	public void ReleaseVoice(int voiceId)
	{
		if ((uint)voiceId >= (uint)_voices.Length) return;
		ref SynthVoice v = ref _voices[voiceId];
		if (!v.Active) return;
		v.BeginRelease();
	}

	public void SetVoiceLoop(int voiceId, bool enabled, int loopStartFrame, int loopEndFrame)
	{
		if ((uint)voiceId >= (uint)_voices.Length) return;
		ref SynthVoice v = ref _voices[voiceId];
		if (!v.Active || v.Wave is null) return;

		int frameCount = v.Wave.FrameCount;
		if ((uint)loopStartFrame >= (uint)frameCount) enabled = false;
		if ((uint)loopEndFrame > (uint)frameCount) loopEndFrame = frameCount;
		if (loopEndFrame <= loopStartFrame) enabled = false;

		v.LoopEnabled = enabled;
		v.LoopStartFrame = loopStartFrame;
		v.LoopEndFrame = loopEndFrame;
	}

	public void MixStereoInterleaved(Span<float> output, int frames)
	{
		if ((uint)frames > (uint)(output.Length / 2))
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frames));
		}

		output.Slice(0, frames * 2).Clear();
		MixStereoInterleavedAdd(output, frames);
	}

	public void MixStereoInterleaved(Span<float> output, int frames, ref MixStats stats)
	{
		if ((uint)frames > (uint)(output.Length / 2))
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frames));
		}

		output.Slice(0, frames * 2).Clear();
		MixStereoInterleavedAdd(output, frames, ref stats);
	}

	public void MixStereoInterleavedAdd(Span<float> output, int frames)
	{
		if ((uint)frames > (uint)(output.Length / 2))
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frames));
		}

		for (int i = 0; i < _voices.Length; i++)
		{
			ref SynthVoice v = ref _voices[i];
			if (!v.Active) continue;
			v.MixIntoStereoInterleaved(output, frames);
		}
	}

	public void MixStereoInterleavedAdd(Span<float> output, int frames, ref MixStats stats)
	{
		if ((uint)frames > (uint)(output.Length / 2))
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frames));
		}

		int activeVoices = 0;
		for (int i = 0; i < _voices.Length; i++)
		{
			ref SynthVoice v = ref _voices[i];
			if (!v.Active) continue;
			activeVoices++;
			v.MixIntoStereoInterleaved(output, frames);
		}

		stats.AddBlock(frames, activeVoices);
	}
}

/// <summary>
/// Lightweight, allocation-free counters for "how much work" was done in the audio engine.
/// Intended for diagnostics / benchmarking, not for real-time critical code paths.
/// </summary>
public struct MixStats
{
	public long FramesMixed;
	public int MixBlocks;
	public long SumActiveVoices;
	public int MaxActiveVoices;

	public void AddBlock(int frames, int activeVoices)
	{
		FramesMixed += frames;
		MixBlocks++;
		SumActiveVoices += activeVoices;
		if (activeVoices > MaxActiveVoices) MaxActiveVoices = activeVoices;
	}

	public readonly double AvgActiveVoices
		=> MixBlocks == 0 ? 0.0 : SumActiveVoices / (double)MixBlocks;
}
