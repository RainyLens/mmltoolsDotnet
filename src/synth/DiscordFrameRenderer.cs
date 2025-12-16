using System;

/// <summary>
/// Renders fixed-size PCM16 frames suitable for feeding an Opus encoder / Discord voice sender.
/// Keeps an internal float buffer to avoid per-frame allocations.
/// </summary>
public sealed class DiscordFrameRenderer
{
	private readonly SynthMixer _mixer;
	private readonly float[] _tmpFloat;
	private readonly int _framesPerBuffer;

	public int SampleRate => _mixer.OutputSampleRate;
	public int Channels => DiscordAudioFormat.Channels;
	public int FramesPerBuffer => _framesPerBuffer;

	public DiscordFrameRenderer(SynthMixer mixer, int frameDurationMs = DiscordAudioFormat.FrameDurationMs)
	{
		_mixer = mixer;
		if (_mixer.OutputSampleRate != DiscordAudioFormat.SampleRate)
		{
			ThrowHelper.ThrowInvalidOperationException("DiscordFrameRenderer requires a 48kHz SynthMixer output.");
		}

		int samplesPerChannel = DiscordAudioFormat.GetSamplesPerChannelPerFrame(frameDurationMs);
		if (samplesPerChannel <= 0)
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frameDurationMs));
		}

		_framesPerBuffer = samplesPerChannel;
		_tmpFloat = new float[_framesPerBuffer * DiscordAudioFormat.Channels];
	}

	/// <summary>
	/// Renders one frame (interleaved stereo) into PCM16.
	/// dst length must be FramesPerBuffer * 2.
	/// </summary>
	public void RenderFrame(Span<short> dst)
	{
		if (dst.Length != _tmpFloat.Length)
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(dst));
		}

		_mixer.MixStereoInterleaved(_tmpFloat, _framesPerBuffer);
		Pcm16Converter.FloatStereoInterleavedToPcm16(_tmpFloat, dst);
	}
}
