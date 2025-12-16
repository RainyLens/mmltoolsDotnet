using System;

public sealed class SynthMixer
{
	private readonly SynthVoice[] _voices;

	public int OutputSampleRate { get; }
	public int MaxVoices => _voices.Length;

	public SynthMixer(int outputSampleRate, int maxVoices)
	{
		if (outputSampleRate <= 0) ThrowHelper.ThrowArgumentOutOfRangeException(nameof(outputSampleRate));
		if (maxVoices <= 0) ThrowHelper.ThrowArgumentOutOfRangeException(nameof(maxVoices));
		OutputSampleRate = outputSampleRate;
		_voices = new SynthVoice[maxVoices];
		for (int i = 0; i < _voices.Length; i++) _voices[i].Reset();
	}

	public int StartVoice(CachedPcmFloatWave wave, float gainLeft = 1, float gainRight = 1, double pitchRatio = 1.0)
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

	public void MixStereoInterleaved(Span<float> output, int frames)
	{
		if ((uint)frames > (uint)(output.Length / 2))
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frames));
		}

		output.Slice(0, frames * 2).Clear();
		for (int i = 0; i < _voices.Length; i++)
		{
			ref SynthVoice v = ref _voices[i];
			if (!v.Active) continue;
			v.MixIntoStereoInterleaved(output, frames);
		}
	}
}
