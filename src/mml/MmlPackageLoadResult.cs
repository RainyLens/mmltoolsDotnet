using System.Collections.Generic;

namespace mml;

public sealed class MmlPackageLoadResult
{
	public List<MmlPart> Parts { get; } = new();
	public List<string> Diagnostics { get; } = new();

	public bool Success => Diagnostics.Count == 0;
}
