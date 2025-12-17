namespace mml;

public sealed class TimedMmlSequence
{
	public required List<TimedMmlEvent> Events { get; init; }
	public required float TotalDurationSeconds { get; init; }
}

public sealed record TimedMmlEvent(float TimestampSeconds, byte Channel, TimedMmlEventType Type);

public enum TimedMmlEventTypeKind
{
	NoteOn,
	NoteOff,
	VolumeChange,
}

public readonly record struct TimedMmlEventType(TimedMmlEventTypeKind Kind, byte Note = 0, byte Velocity = 0, byte Volume = 0)
{
	public static TimedMmlEventType NoteOn(byte note, byte velocity)
		=> new(TimedMmlEventTypeKind.NoteOn, Note: note, Velocity: velocity);

	public static TimedMmlEventType NoteOff(byte note)
		=> new(TimedMmlEventTypeKind.NoteOff, Note: note);

	public static TimedMmlEventType VolumeChange(byte volume)
		=> new(TimedMmlEventTypeKind.VolumeChange, Volume: volume);
}
