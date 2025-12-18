using System;
using System.Collections.Generic;
using mml;

public sealed class TimedMmlSequencer
{
	private readonly SynthMixer _mixer;
	private readonly DlsSoundBank _bank;
	private readonly TimedMmlSequence _sequence;
	private readonly byte _program;
	private readonly byte[] _programByChannel = new byte[16];
	private readonly bool _useProgramByChannel;

	private readonly float[] _channelVolume = new float[16];
	private readonly Dictionary<int, int> _activeVoiceByChannelNote = new();

	private int _eventIndex;
	private long _currentFrame;

	public TimedMmlSequencer(SynthMixer mixer, DlsSoundBank bank, TimedMmlSequence sequence, byte program = 0)
	{
		ArgumentNullException.ThrowIfNull(mixer);
		ArgumentNullException.ThrowIfNull(bank);
		ArgumentNullException.ThrowIfNull(sequence);

		_mixer = mixer;
		_bank = bank;
		_sequence = sequence;
		_program = program;
		_useProgramByChannel = false;

		Reset();
	}

	public TimedMmlSequencer(SynthMixer mixer, DlsSoundBank bank, TimedMmlSequence sequence, ReadOnlySpan<byte> programByChannel, byte defaultProgram = 0)
	{
		ArgumentNullException.ThrowIfNull(mixer);
		ArgumentNullException.ThrowIfNull(bank);
		ArgumentNullException.ThrowIfNull(sequence);

		_mixer = mixer;
		_bank = bank;
		_sequence = sequence;
		_program = defaultProgram;
		_useProgramByChannel = true;

		for (int i = 0; i < _programByChannel.Length; i++)
		{
			_programByChannel[i] = defaultProgram;
		}
		int n = Math.Min(programByChannel.Length, _programByChannel.Length);
		for (int i = 0; i < n; i++)
		{
			_programByChannel[i] = programByChannel[i];
		}

		Reset();
	}

	public int OutputSampleRate => _mixer.OutputSampleRate;

	public double TimeSeconds => _currentFrame / (double)OutputSampleRate;

	public bool IsFinished
		=> _eventIndex >= _sequence.Events.Count && _activeVoiceByChannelNote.Count == 0;

	public void Reset()
	{
		_eventIndex = 0;
		_currentFrame = 0;
		_activeVoiceByChannelNote.Clear();
		for (int i = 0; i < _channelVolume.Length; i++) _channelVolume[i] = 1.0f;
	}

	public void RenderStereoInterleaved(Span<float> output, int frames)
	{
		if ((uint)frames > (uint)(output.Length / 2))
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frames));
		}

		Span<float> dst = output.Slice(0, frames * 2);
		dst.Clear();
		RenderStereoInterleavedAdd(dst, frames);
	}

	public void RenderStereoInterleaved(Span<float> output, int frames, ref MixStats stats)
	{
		if ((uint)frames > (uint)(output.Length / 2))
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frames));
		}

		Span<float> dst = output.Slice(0, frames * 2);
		dst.Clear();
		RenderStereoInterleavedAdd(dst, frames, ref stats);
	}

	/// <summary>
	/// Renders into <paramref name="output"/> by adding (mixing) samples to the existing contents.
	/// The caller is responsible for clearing the buffer if needed.
	/// </summary>
	public void RenderStereoInterleavedAdd(Span<float> output, int frames)
	{
		if ((uint)frames > (uint)(output.Length / 2))
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frames));
		}

		Span<float> dst = output.Slice(0, frames * 2);

		int remainingFrames = frames;
		int dstFrameOffset = 0;

		while (remainingFrames > 0)
		{
			ProcessDueEvents();

			long nextEventFrame = GetNextEventFrame();
			long framesUntilNext = nextEventFrame == long.MaxValue ? long.MaxValue : nextEventFrame - _currentFrame;
			if (framesUntilNext < 0) framesUntilNext = 0;

			int segmentFrames = framesUntilNext >= int.MaxValue
				? remainingFrames
				: Math.Min(remainingFrames, (int)framesUntilNext);

			if (segmentFrames == 0)
			{
				// There is at least one event exactly at the current frame.
				// Loop back to ProcessDueEvents() to consume it.
				if (nextEventFrame != long.MaxValue) continue;
				segmentFrames = remainingFrames;
			}

			_mixer.MixStereoInterleavedAdd(dst.Slice(dstFrameOffset * 2), segmentFrames);

			dstFrameOffset += segmentFrames;
			remainingFrames -= segmentFrames;
			_currentFrame += segmentFrames;
		}
	}

	public void RenderStereoInterleavedAdd(Span<float> output, int frames, ref MixStats stats)
	{
		if ((uint)frames > (uint)(output.Length / 2))
		{
			ThrowHelper.ThrowArgumentOutOfRangeException(nameof(frames));
		}

		Span<float> dst = output.Slice(0, frames * 2);

		int remainingFrames = frames;
		int dstFrameOffset = 0;

		while (remainingFrames > 0)
		{
			ProcessDueEvents();

			long nextEventFrame = GetNextEventFrame();
			long framesUntilNext = nextEventFrame == long.MaxValue ? long.MaxValue : nextEventFrame - _currentFrame;
			if (framesUntilNext < 0) framesUntilNext = 0;

			int segmentFrames = framesUntilNext >= int.MaxValue
				? remainingFrames
				: Math.Min(remainingFrames, (int)framesUntilNext);

			if (segmentFrames == 0)
			{
				// There is at least one event exactly at the current frame.
				// Loop back to ProcessDueEvents() to consume it.
				if (nextEventFrame != long.MaxValue) continue;
				segmentFrames = remainingFrames;
			}

			_mixer.MixStereoInterleavedAdd(dst.Slice(dstFrameOffset * 2), segmentFrames, ref stats);

			dstFrameOffset += segmentFrames;
			remainingFrames -= segmentFrames;
			_currentFrame += segmentFrames;
		}
	}

	private void ProcessDueEvents()
	{
		List<TimedMmlEvent> events = _sequence.Events;
		while (_eventIndex < events.Count)
		{
			TimedMmlEvent e = events[_eventIndex];
			long eventFrame = GetEventFrame(e);
			if (eventFrame > _currentFrame) break;
			_eventIndex++;
			HandleEvent(e);
		}
	}

	private long GetNextEventFrame()
	{
		if (_eventIndex >= _sequence.Events.Count) return long.MaxValue;
		return GetEventFrame(_sequence.Events[_eventIndex]);
	}

	private long GetEventFrame(TimedMmlEvent e)
	{
		// Sample-accurate scheduling: convert event time to an output-frame index.
		// Use rounding to minimize systematic drift.
		double t = e.TimestampSeconds;
		if (t <= 0) return 0;
		double f = t * OutputSampleRate;
		long frame = (long)Math.Round(f, MidpointRounding.AwayFromZero);
		return frame < 0 ? 0 : frame;
	}

	private void HandleEvent(TimedMmlEvent e)
	{
		byte channel = e.Channel;
		int channelIndex = channel & 0x0F;

		switch (e.Type.Kind)
		{
			case TimedMmlEventTypeKind.VolumeChange:
				// CHANGE (2025-12-16): Map MML volume to gain using a dB curve.
				// Previously we used a linear map: gain = v/127.
				// Linear steps feel too coarse; a simple dB mapping provides more even perceived loudness.
				_channelVolume[channelIndex] = VolumeToGainDb(e.Type.Volume);
				break;

			case TimedMmlEventTypeKind.NoteOn:
				NoteOn(channel, e.Type.Note, e.Type.Velocity);
				break;

			case TimedMmlEventTypeKind.NoteOff:
				NoteOff(channel, e.Type.Note);
				break;
		}
	}

	private void NoteOn(byte channel, byte note, byte velocity)
	{
		int key = (channel << 8) | note;
		if (_activeVoiceByChannelNote.TryGetValue(key, out int existingVoiceId))
		{
			_mixer.ReleaseVoice(existingVoiceId);
			_activeVoiceByChannelNote.Remove(key);
		}

		byte program = _useProgramByChannel ? _programByChannel[channel & 0x0F] : _program;
		if (!_bank.TryGetSample(program, note, out DlsSoundBank.SampleSpec spec))
		{
			return;
		}

		float channelVol = _channelVolume[channel & 0x0F];
		float vel = velocity / 127.0f;
		float gain = channelVol * vel;

		int? releaseFrames = null;
		if (spec.LoopEnabled && spec.ReleaseSeconds > 0)
		{
			releaseFrames = Math.Max(1, (int)Math.Round(spec.ReleaseSeconds * OutputSampleRate));
		}

		int voiceId = _mixer.StartVoice(
			spec.Wave,
			gainLeft: gain,
			gainRight: gain,
			pitchRatio: spec.PitchRatio,
			attackFrames: null,
			releaseFrames: releaseFrames);
		if (voiceId < 0) return;

		if (spec.LoopEnabled)
		{
			_mixer.SetVoiceLoop(voiceId, enabled: true, spec.LoopStartFrame, spec.LoopEndFrame);
		}

		_activeVoiceByChannelNote[key] = voiceId;
	}

	private void NoteOff(byte channel, byte note)
	{
		int key = (channel << 8) | note;
		if (_activeVoiceByChannelNote.TryGetValue(key, out int voiceId))
		{
			_mixer.ReleaseVoice(voiceId);
			_activeVoiceByChannelNote.Remove(key);
		}
	}

	private static float VolumeToGainDb(byte volume)
	{
		if (volume == 0) return 0.0f;

		// MML volume spec: [1..15].
		// Map [1..15] to [-24dB..0dB] for more usable steps in a 4-bit range.
		float norm = Math.Clamp(volume, (byte)0, (byte)15) / 15.0f;
		float db = -24.0f * (1.0f - norm);
		return MathF.Pow(10.0f, db / 20.0f);
	}
}
