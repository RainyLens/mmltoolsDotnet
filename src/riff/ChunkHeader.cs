using System.Runtime.InteropServices;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct ChunkHeader
{
    public readonly FourCC Id;   // "RIFF", "fmt " 등
    public readonly uint Size; // Data 크기
}
