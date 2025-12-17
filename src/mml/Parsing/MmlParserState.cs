namespace mml;

internal readonly record struct MmlParserState(float Tempo, int Octave, float DefaultLengthBeats, byte Volume)
{
	// MML volume is treated as a 4-bit value in many environments.
	// User spec: V=0..15, default=8, values >15 clamp to 15.
	public static MmlParserState Default => new(Tempo: 120.0f, Octave: 4, DefaultLengthBeats: 1.0f, Volume: 8);
}
