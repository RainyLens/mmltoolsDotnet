namespace mml.tests;

public sealed class ParseTests
{
    [Fact]
    public void Parse_simple_melody()
    {
        string mmlText = "O4 C E G";
        MmlSong song = MmlParser.Parse(mmlText);

        Assert.Single(song.Tracks);
        MmlTrack track = song.Tracks[0];

        Assert.Equal(
            new MmlEvent[]
            {
                new MmlNoteEvent(Pitch: 60, LengthBeats: 1.0f),
                new MmlNoteEvent(Pitch: 64, LengthBeats: 1.0f),
                new MmlNoteEvent(Pitch: 67, LengthBeats: 1.0f),
            },
            track.Events.Where(e => e is MmlNoteEvent).ToArray());
    }

    [Fact]
    public void Parse_with_modifiers()
    {
        string mmlText = "O4 C+ D- E.";
        MmlSong song = MmlParser.Parse(mmlText);

        Assert.Single(song.Tracks);
        MmlTrack track = song.Tracks[0];
        MmlEvent[] notes = track.Events.Where(e => e is MmlNoteEvent).ToArray();

        Assert.Equal(
            new MmlEvent[]
            {
                new MmlNoteEvent(Pitch: 61, LengthBeats: 1.0f),
                new MmlNoteEvent(Pitch: 61, LengthBeats: 1.0f),
                new MmlNoteEvent(Pitch: 64, LengthBeats: 1.5f),
            },
            notes);
    }

    [Fact]
    public void Parse_length_and_rest()
    {
        string mmlText = "L8 C D R E";
        MmlSong song = MmlParser.Parse(mmlText);

        Assert.Single(song.Tracks);
        MmlTrack track = song.Tracks[0];
        MmlEvent[] musicalEvents = track.Events.Where(e => e is MmlNoteEvent or MmlRestEvent).ToArray();

        Assert.Equal(
            new MmlEvent[]
            {
                new MmlNoteEvent(Pitch: 60, LengthBeats: 0.5f),
                new MmlNoteEvent(Pitch: 62, LengthBeats: 0.5f),
                new MmlRestEvent(LengthBeats: 0.5f),
                new MmlNoteEvent(Pitch: 64, LengthBeats: 0.5f),
            },
            musicalEvents);
    }

    [Fact]
    public void Parse_dotted_rest_and_multi_dot_note()
    {
        // L8 => 기본 0.5 beat, R. => 0.75 beat, C.. => 0.5 * 1.75 = 0.875 beat
        string mmlText = "l8 r. c.."; // case-insensitive 확인 포함
        MmlSong song = MmlParser.Parse(mmlText);
        MmlTrack track = Assert.Single(song.Tracks);
        MmlEvent[] ev = track.Events.Where(e => e is MmlRestEvent or MmlNoteEvent).ToArray();

        Assert.Collection(
            ev,
            e => Assert.InRange(((MmlRestEvent)e).LengthBeats, 0.749f, 0.751f),
            e =>
            {
                var n = (MmlNoteEvent)e;
                Assert.Equal(60, n.Pitch);
                Assert.InRange(n.LengthBeats, 0.874f, 0.876f);
            });
    }

    [Fact]
    public void Parse_dotted_default_length_applies_to_lengthless_rest()
    {
        // L1. => default = 4 beats * 1.5 = 6 beats
        MmlSong song = MmlParser.Parse("l1. r r;");
        MmlTrack track = Assert.Single(song.Tracks);
        MmlRestEvent[] rests = track.Events.OfType<MmlRestEvent>().ToArray();
        Assert.Equal(2, rests.Length);
        Assert.InRange(rests[0].LengthBeats, 5.999f, 6.001f);
        Assert.InRange(rests[1].LengthBeats, 5.999f, 6.001f);
    }

    [Fact]
    public void Parse_note_number_compat_N60_is_C5()
    {
        // NOTE-NUMBER COMPAT: N60 should map to the same pitch as O5 C (C5).
        MmlSong song = MmlParser.Parse("o5 c n60;");
        MmlTrack track = Assert.Single(song.Tracks);
        byte[] pitches = track.Events
            .Where(e => e is MmlNoteEvent or MmlNoteNumberEvent)
            .Select(e => e is MmlNoteEvent n ? n.Pitch : ((MmlNoteNumberEvent)e).NoteNumber)
            .ToArray();

        Assert.Equal(new byte[] { 72, 72 }, pitches);
    }

    [Fact]
    public void Parse_bracket_loop_repeats_notes()
    {
        MmlSong song = MmlParser.Parse("o4 [c]4;");
        MmlTrack track = Assert.Single(song.Tracks);
        byte[] pitches = track.Events.OfType<MmlNoteEvent>().Select(n => n.Pitch).ToArray();
        Assert.Equal(new byte[] { 60, 60, 60, 60 }, pitches);
    }

    [Fact]
    public void Parse_bracket_loop_accumulates_octave_shifts()
    {
        // Re-parsing loop body is required so that stateful relative octave changes accumulate.
        // o4 [>c]3 c; => C5, C6, C7 then final C7
        MmlSong song = MmlParser.Parse("o4 [>c]3 c;");
        MmlTrack track = Assert.Single(song.Tracks);
        byte[] pitches = track.Events.OfType<MmlNoteEvent>().Select(n => n.Pitch).ToArray();
        Assert.Equal(new byte[] { 72, 84, 96, 108 }, pitches);
    }

    [Fact]
    public void Parse_nested_bracket_loops()
    {
        // [c[d]2]2 => c d d c d d
        MmlSong song = MmlParser.Parse("o4 [c[d]2]2;");
        MmlTrack track = Assert.Single(song.Tracks);
        byte[] pitches = track.Events.OfType<MmlNoteEvent>().Select(n => n.Pitch).ToArray();
        Assert.Equal(new byte[] { 60, 62, 62, 60, 62, 62 }, pitches);
    }
}

public sealed class TimedSequenceTests
{
    [Fact]
    public void Tie_merges_same_pitch_notes()
    {
        string mmlText = "O4 C4& C4";
        MmlSong song = MmlParser.Parse(mmlText);
        MmlTrack track = Assert.Single(song.Tracks);
        MmlNoteEvent[] notes = track.Events.OfType<MmlNoteEvent>().ToArray();
        Assert.Equal(2, notes.Length);
        Assert.True(notes[0].TieToNext);
        Assert.True(notes[1].TieFromPrevious);

        TimedMmlSequence seq = MmlToTimedSequence.FromSong(song);
        // merge되어 NoteOn/Off 2개만 나와야 함
        Assert.Equal(2, seq.Events.Count(e => e.Type.Kind is TimedMmlEventTypeKind.NoteOn or TimedMmlEventTypeKind.NoteOff));
        Assert.InRange(seq.TotalDurationSeconds, 0.99f, 1.01f); // 2 beats @120bpm = 1.0s (기본 tempo)
    }

    [Fact]
    public void TimedSequence_duration_matches_quarter_notes()
    {
        string mmlText = "T120 O4 C4 D4 E4";
        MmlSong song = MmlParser.Parse(mmlText);
        TimedMmlSequence seq = MmlToTimedSequence.FromSong(song);

        // 3 notes x (on+off) = 6
        Assert.Equal(6, seq.Events.Count(e => e.Type.Kind is TimedMmlEventTypeKind.NoteOn or TimedMmlEventTypeKind.NoteOff));

        // 3 quarter notes @120BPM = 1.5s
        Assert.InRange(seq.TotalDurationSeconds, 1.49f, 1.51f);
    }

    [Fact]
    public void Multi_track_timing_event_count()
    {
        // 트랙 분리는 ','로 지원
        string mmlText = "C D, E F";
        MmlSong song = MmlParser.Parse(mmlText);
        TimedMmlSequence seq = MmlToTimedSequence.FromSong(song);

        // 2 tracks x 2 notes x (on+off) = 8
        Assert.Equal(8, seq.Events.Count(e => e.Type.Kind is TimedMmlEventTypeKind.NoteOn or TimedMmlEventTypeKind.NoteOff));
    }

    [Fact]
    public void Default_volume_is_8_in_timed_sequence()
    {
        // Spec: default V is 8 (0..15 scale). Conversion injects an explicit volume at t=0.
        TimedMmlSequence seq = MmlToTimedSequence.FromSong(MmlParser.Parse("o4 c;"));
        TimedMmlEvent first = seq.Events[0];
        Assert.Equal(TimedMmlEventTypeKind.VolumeChange, first.Type.Kind);
        Assert.Equal((byte)8, first.Type.Volume);
        Assert.Equal(0.0f, first.TimestampSeconds);
    }

    [Fact]
    public void Tempo_first_track_first_T_is_inherited_by_later_tracks()
    {
        // 1번 트랙(트랙0)의 '첫 T'는 이후 트랙 시작에 암묵 적용되어야 한다.
        string mmlText = "t60 o4 c4, o4 c4;";
        MmlSong song = MmlParser.Parse(mmlText);
        Assert.Equal(2, song.Tracks.Count);

        TimedMmlSequence seq = MmlToTimedSequence.FromSong(song);
        var offs0 = seq.Events.Where(e => e.Channel == 0 && e.Type.Kind == TimedMmlEventTypeKind.NoteOff).ToArray();
        var offs1 = seq.Events.Where(e => e.Channel == 1 && e.Type.Kind == TimedMmlEventTypeKind.NoteOff).ToArray();
        Assert.Single(offs0);
        Assert.Single(offs1);

        // Both tracks: 1 beat @ 60bpm = 1.0s
        Assert.InRange(offs0[0].TimestampSeconds, 0.99f, 1.01f);
        Assert.InRange(offs1[0].TimestampSeconds, 0.99f, 1.01f);
    }

    [Fact]
    public void Tempo_first_track_later_T_does_not_affect_other_tracks()
    {
        // 트랙0의 첫 T(=60)만 이후 트랙에 적용되어야 하며,
        // 트랙0에서 나중에 바뀌는 T는 다른 트랙에 전파되면 안 된다.
        string mmlText = "t60 o4 c4 t240 c4, o4 c4;";
        TimedMmlSequence seq = MmlToTimedSequence.FromSong(MmlParser.Parse(mmlText));

        var offs0 = seq.Events.Where(e => e.Channel == 0 && e.Type.Kind == TimedMmlEventTypeKind.NoteOff).ToArray();
        var offs1 = seq.Events.Where(e => e.Channel == 1 && e.Type.Kind == TimedMmlEventTypeKind.NoteOff).ToArray();
        Assert.Equal(2, offs0.Length);
        Assert.Single(offs1);

        // track0: first note 1.0s (60bpm), second note +0.25s (240bpm) => 1.25s
        Assert.InRange(offs0[0].TimestampSeconds, 0.99f, 1.01f);
        Assert.InRange(offs0[1].TimestampSeconds, 1.24f, 1.26f);
        // track1: should still be 60bpm => 1.0s
        Assert.InRange(offs1[0].TimestampSeconds, 0.99f, 1.01f);
    }

    [Fact]
    public void Volume_first_track_first_V_is_inherited_by_later_tracks_in_events()
    {
        // 트랙0의 첫 V 값이 이후 트랙 시작 이벤트로 주입되는지 확인.
		MmlSong song = MmlParser.Parse("v12 o4 c, o4 c;");
        Assert.Equal(2, song.Tracks.Count);

        MmlSetVolumeEvent v0 = Assert.IsType<MmlSetVolumeEvent>(song.Tracks[0].Events.First(e => e is MmlSetVolumeEvent));
        MmlSetVolumeEvent v1 = Assert.IsType<MmlSetVolumeEvent>(song.Tracks[1].Events.First(e => e is MmlSetVolumeEvent));
        Assert.Equal((byte)12, v0.Volume);
        Assert.Equal((byte)12, v1.Volume);
    }

    [Fact]
    public void Volume_is_clamped_to_0_15()
    {
        MmlSong song = MmlParser.Parse("v40 o4 c;");
        MmlSetVolumeEvent v0 = Assert.IsType<MmlSetVolumeEvent>(song.Tracks[0].Events.First(e => e is MmlSetVolumeEvent));
        Assert.Equal((byte)15, v0.Volume);
    }
}
