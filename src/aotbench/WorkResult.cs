// Helper value type for the NativeAOT harness.
// Kept in a separate file because top-level programs cannot declare types inline.

public readonly record struct WorkResult(int Checksum, MixStats PartStats, MixStats EnsembleStats);
