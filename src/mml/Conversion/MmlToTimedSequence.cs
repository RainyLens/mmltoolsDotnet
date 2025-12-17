namespace mml;

public static class MmlToTimedSequence
{
	public enum TempoPolicy
	{
		PerTrack,
		Global,
	}

	public static TimedMmlSequence FromSong(MmlSong song)
		=> FromSong(song, TempoPolicy.PerTrack);

	public static TimedMmlSequence FromSong(MmlSong song, TempoPolicy tempoPolicy)
	{
		ArgumentNullException.ThrowIfNull(song);

		List<OrderedEvent> ordered = new();
		int order = 0;

		List<TempoPoint>? globalTempo = tempoPolicy == TempoPolicy.Global
			? BuildGlobalTempoMap(song)
			: null;

		for (int channel = 0; channel < song.Tracks.Count; channel++)
		{
			byte midiChannel = (byte)Math.Min(channel, 15);
			IEnumerable<TimedMmlEvent> trackEvents = tempoPolicy switch
			{
				TempoPolicy.Global => ConvertTrackGlobalTempo(song.Tracks[channel].Events, midiChannel, globalTempo!),
				_ => ConvertTrack(song.Tracks[channel].Events, midiChannel),
			};
			foreach (TimedMmlEvent e in trackEvents)
			{
				ordered.Add(new OrderedEvent(e, order++));
			}
		}

		ordered.Sort(static (a, b) =>
		{
			int c = a.Event.TimestampSeconds.CompareTo(b.Event.TimestampSeconds);
			if (c != 0) return c;
			return a.Order.CompareTo(b.Order);
		});

		List<TimedMmlEvent> all = new(ordered.Count);
		for (int i = 0; i < ordered.Count; i++) all.Add(ordered[i].Event);

		float total = all.Count == 0 ? 0 : all[^1].TimestampSeconds;
		return new TimedMmlSequence { Events = all, TotalDurationSeconds = total };
	}

	private readonly struct OrderedEvent
	{
		public readonly TimedMmlEvent Event;
		public readonly int Order;

		public OrderedEvent(TimedMmlEvent e, int order)
		{
			Event = e;
			Order = order;
		}
	}

	private static IEnumerable<TimedMmlEvent> ConvertTrack(IEnumerable<MmlEvent> events, byte channel)
	{
		List<TimedMmlEvent> result = new();
		float currentTime = 0.0f;
		float tempo = 120.0f;
		// Treat MML 'V' as channel volume (expression), not per-note velocity.
		// Keep NoteOn velocity constant to avoid applying volume twice (velocity * volume).
		byte velocity = 127;
		byte volume = MmlParserState.Default.Volume;

		// Ensure each track starts with an explicit volume so playback is consistent
		// when tracks are rendered together vs separately.
		result.Add(new TimedMmlEvent(0.0f, channel, TimedMmlEventType.VolumeChange(volume)));

		bool noteHeld = false;
		byte heldPitch = 0;

		foreach (MmlEvent e in events)
		{
			switch (e)
			{
				case MmlNoteEvent note:
				{
					byte pitch = note.Pitch;
					if (!note.TieFromPrevious || !noteHeld || heldPitch != pitch)
					{
						if (noteHeld)
						{
							result.Add(new TimedMmlEvent(currentTime, channel, TimedMmlEventType.NoteOff(heldPitch)));
							noteHeld = false;
						}
						result.Add(new TimedMmlEvent(currentTime, channel, TimedMmlEventType.NoteOn(pitch, velocity)));
						noteHeld = true;
						heldPitch = pitch;
					}

					currentTime += BeatsToSeconds(note.LengthBeats, tempo);
					if (!note.TieToNext)
					{
						result.Add(new TimedMmlEvent(currentTime, channel, TimedMmlEventType.NoteOff(pitch)));
						noteHeld = false;
					}
					break;
				}
				case MmlNoteNumberEvent noteNumber:
				{
					byte pitch = noteNumber.NoteNumber;
					if (!noteNumber.TieFromPrevious || !noteHeld || heldPitch != pitch)
					{
						if (noteHeld)
						{
							result.Add(new TimedMmlEvent(currentTime, channel, TimedMmlEventType.NoteOff(heldPitch)));
							noteHeld = false;
						}
						result.Add(new TimedMmlEvent(currentTime, channel, TimedMmlEventType.NoteOn(pitch, velocity)));
						noteHeld = true;
						heldPitch = pitch;
					}

					currentTime += BeatsToSeconds(noteNumber.LengthBeats, tempo);
					if (!noteNumber.TieToNext)
					{
						result.Add(new TimedMmlEvent(currentTime, channel, TimedMmlEventType.NoteOff(pitch)));
						noteHeld = false;
					}
					break;
				}
				case MmlRestEvent rest:
					if (noteHeld)
					{
						result.Add(new TimedMmlEvent(currentTime, channel, TimedMmlEventType.NoteOff(heldPitch)));
						noteHeld = false;
					}
					currentTime += BeatsToSeconds(rest.LengthBeats, tempo);
					break;
				case MmlSetTempoEvent setTempo:
					tempo = setTempo.Bpm;
					break;
				case MmlSetVolumeEvent setVolume:
					volume = setVolume.Volume;
					result.Add(new TimedMmlEvent(currentTime, channel, TimedMmlEventType.VolumeChange(setVolume.Volume)));
					break;
				default:
					break;
			}
		}

		if (noteHeld)
		{
			result.Add(new TimedMmlEvent(currentTime, channel, TimedMmlEventType.NoteOff(heldPitch)));
		}

		return result;
	}

	private readonly record struct TempoPoint(double Beat, float Bpm, double SecondsAtBeat);

	private static List<TempoPoint> BuildGlobalTempoMap(MmlSong song)
	{
		var points = new List<(double beat, int order, float bpm)>();
		int order = 0;
		for (int ti = 0; ti < song.Tracks.Count; ti++)
		{
			double beat = 0;
			foreach (MmlEvent ev in song.Tracks[ti].Events)
			{
				switch (ev)
				{
					case MmlSetTempoEvent t:
						points.Add((beat, order++, t.Bpm));
						break;
					case MmlNoteEvent n:
						beat += n.LengthBeats;
						break;
					case MmlNoteNumberEvent nn:
						beat += nn.LengthBeats;
						break;
					case MmlRestEvent r:
						beat += r.LengthBeats;
						break;
				}
			}
		}

		if (points.Count == 0 || points.All(p => p.beat != 0))
		{
			points.Add((0, int.MaxValue, 120));
		}

		points.Sort(static (a, b) =>
		{
			int c = a.beat.CompareTo(b.beat);
			if (c != 0) return c;
			return a.order.CompareTo(b.order);
		});

		// Dedup by beat, keep the last tempo at that beat.
		var dedup = new List<(double beat, float bpm)>();
		for (int i = 0; i < points.Count; i++)
		{
			var p = points[i];
			if (dedup.Count != 0 && Math.Abs(dedup[^1].beat - p.beat) < 1e-9)
			{
				dedup[^1] = (p.beat, p.bpm);
			}
			else
			{
				dedup.Add((p.beat, p.bpm));
			}
		}

		var map = new List<TempoPoint>(dedup.Count);
		double sec = 0;
		for (int i = 0; i < dedup.Count; i++)
		{
			double beat = dedup[i].beat;
			float bpm = dedup[i].bpm;
			if (i > 0)
			{
				var prev = dedup[i - 1];
				sec += (beat - prev.beat) * (60.0 / prev.bpm);
			}
			map.Add(new TempoPoint(beat, bpm, sec));
		}

		return map;
	}

	private static double SecondsAtBeat(double beat, List<TempoPoint> map)
	{
		int lo = 0;
		int hi = map.Count - 1;
		while (lo <= hi)
		{
			int mid = lo + ((hi - lo) / 2);
			if (map[mid].Beat <= beat) lo = mid + 1;
			else hi = mid - 1;
		}
		int idx = Math.Max(0, lo - 1);
		TempoPoint p = map[idx];
		return p.SecondsAtBeat + (beat - p.Beat) * (60.0 / p.Bpm);
	}

	private static IEnumerable<TimedMmlEvent> ConvertTrackGlobalTempo(IEnumerable<MmlEvent> events, byte channel, List<TempoPoint> globalTempo)
	{
		List<TimedMmlEvent> result = new();
		double beat = 0.0;
		// Keep NoteOn velocity constant to avoid applying volume twice (velocity * volume).
		byte velocity = 127;
		byte volume = MmlParserState.Default.Volume;

		// Ensure each track starts with an explicit volume so playback is consistent.
		result.Add(new TimedMmlEvent(0.0f, channel, TimedMmlEventType.VolumeChange(volume)));

		bool noteHeld = false;
		byte heldPitch = 0;

		foreach (MmlEvent e in events)
		{
			switch (e)
			{
				case MmlNoteEvent note:
				{
					byte pitch = note.Pitch;
					double t0 = SecondsAtBeat(beat, globalTempo);
					double b1 = beat + note.LengthBeats;
					double t1 = SecondsAtBeat(b1, globalTempo);

					if (!note.TieFromPrevious || !noteHeld || heldPitch != pitch)
					{
						if (noteHeld)
						{
							double th = SecondsAtBeat(beat, globalTempo);
							result.Add(new TimedMmlEvent((float)th, channel, TimedMmlEventType.NoteOff(heldPitch)));
							noteHeld = false;
						}
						result.Add(new TimedMmlEvent((float)t0, channel, TimedMmlEventType.NoteOn(pitch, velocity)));
						noteHeld = true;
						heldPitch = pitch;
					}

					beat = b1;
					if (!note.TieToNext)
					{
						result.Add(new TimedMmlEvent((float)t1, channel, TimedMmlEventType.NoteOff(pitch)));
						noteHeld = false;
					}
					break;
				}
				case MmlNoteNumberEvent noteNumber:
				{
					byte pitch = noteNumber.NoteNumber;
					double t0 = SecondsAtBeat(beat, globalTempo);
					double b1 = beat + noteNumber.LengthBeats;
					double t1 = SecondsAtBeat(b1, globalTempo);

					if (!noteNumber.TieFromPrevious || !noteHeld || heldPitch != pitch)
					{
						if (noteHeld)
						{
							double th = SecondsAtBeat(beat, globalTempo);
							result.Add(new TimedMmlEvent((float)th, channel, TimedMmlEventType.NoteOff(heldPitch)));
							noteHeld = false;
						}
						result.Add(new TimedMmlEvent((float)t0, channel, TimedMmlEventType.NoteOn(pitch, velocity)));
						noteHeld = true;
						heldPitch = pitch;
					}

					beat = b1;
					if (!noteNumber.TieToNext)
					{
						result.Add(new TimedMmlEvent((float)t1, channel, TimedMmlEventType.NoteOff(pitch)));
						noteHeld = false;
					}
					break;
				}
				case MmlRestEvent rest:
					if (noteHeld)
					{
						double th = SecondsAtBeat(beat, globalTempo);
						result.Add(new TimedMmlEvent((float)th, channel, TimedMmlEventType.NoteOff(heldPitch)));
						noteHeld = false;
					}
					beat += rest.LengthBeats;
					break;
				case MmlSetTempoEvent:
					// Global tempo is applied via the precomputed map.
					break;
				case MmlSetVolumeEvent setVolume:
					volume = setVolume.Volume;
					{
						double t = SecondsAtBeat(beat, globalTempo);
						result.Add(new TimedMmlEvent((float)t, channel, TimedMmlEventType.VolumeChange(volume)));
					}
					break;
				default:
					break;
			}
		}

		if (noteHeld)
		{
			double t = SecondsAtBeat(beat, globalTempo);
			result.Add(new TimedMmlEvent((float)t, channel, TimedMmlEventType.NoteOff(heldPitch)));
		}

		return result;
	}

	private static float BeatsToSeconds(float beats, float bpm)
		=> (beats * 60.0f) / bpm;
}
