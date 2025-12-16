using System;

public static class DiscordAudioFormat
{
	// Discord voice (and Opus) commonly operate at 48kHz.
	public const int SampleRate = 48_000;
	public const int Channels = 2;

	// 20ms frame is a common, stable choice for voice packetization.
	public const int FrameDurationMs = 20;
	public const int FramesPerSecond = 1000 / FrameDurationMs;
	public const int SamplesPerChannelPerFrame = SampleRate / FramesPerSecond; // 960
	public const int SamplesInterleavedPerFrame = SamplesPerChannelPerFrame * Channels; // 1920

	public static int GetSamplesPerChannelPerFrame(int frameDurationMs)
	{
		return frameDurationMs switch
		{
			2 => 96,
			5 => 240,
			10 => 480,
			20 => 960,
			40 => 1920,
			60 => 2880,
			_ => -1,
		};
	}
}
