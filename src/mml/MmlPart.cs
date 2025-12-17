namespace mml;

public sealed class MmlPart
{
	public string Name { get; }
	public MmlThreeChannel Mml { get; }

	public MmlPart(string name, MmlThreeChannel mml)
	{
		Name = name;
		Mml = mml;
	}
}
