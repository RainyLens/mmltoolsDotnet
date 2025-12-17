namespace mml;

public abstract record MmlEvent;

public sealed record MmlNoteEvent(
	byte Pitch,
	float LengthBeats,
	bool TieFromPrevious = false,
	bool TieToNext = false) : MmlEvent;

public sealed record MmlNoteNumberEvent(
	byte NoteNumber,
	float LengthBeats,
	bool TieFromPrevious = false,
	bool TieToNext = false) : MmlEvent;

public sealed record MmlRestEvent(float LengthBeats) : MmlEvent;
public sealed record MmlSetInstrumentEvent(byte Instrument) : MmlEvent;
public sealed record MmlSetTempoEvent(float Bpm) : MmlEvent;
public sealed record MmlSetVolumeEvent(byte Volume) : MmlEvent;
