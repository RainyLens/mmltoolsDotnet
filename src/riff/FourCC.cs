[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 1)]
public readonly struct FourCC
{
    public readonly uint Value;

    public FourCC(uint value) => Value = value;

    // 문자열에서 암시적 변환 (MemoryMarshal로 제로 할당 최적화)
    public static implicit operator FourCC(string s)
    {
        if (s.Length != 4) ThrowHelper.ThrowArgumentException_FourCCMustBe4Chars(nameof(s));
        Span<byte> bytes = stackalloc byte[4];
        System.Text.Encoding.ASCII.GetBytes(s, bytes);
        if (!BitConverter.IsLittleEndian)
        {
            bytes.Reverse();
        }
        return new FourCC(System.Runtime.InteropServices.MemoryMarshal.Read<uint>(bytes));
    }
    
    // 비교 연산자 오버로딩
    public static bool operator ==(FourCC left, FourCC right) => left.Value == right.Value;
    public static bool operator !=(FourCC left, FourCC right) => left.Value != right.Value;
    
    // 디버깅용 표시
    public override string ToString()
    {
        Span<byte> bytes = stackalloc byte[4];
        System.Runtime.InteropServices.MemoryMarshal.Write(bytes, in Value);
        if (!BitConverter.IsLittleEndian)
        {
            bytes.Reverse();
        }
        return System.Text.Encoding.ASCII.GetString(bytes);
    }

    public override bool Equals(object? obj)
    {
        if (obj is FourCC other)
        {
            return this == other;
        }
        return false;
    }

    public override int GetHashCode()
    {
        return Value.GetHashCode();
    }
}


public static class Consts
{
    public static readonly FourCC RIFF = "RIFF";
    public static readonly FourCC LIST = "LIST";
    public static readonly FourCC FMT  = "fmt ";
    public static readonly FourCC DATA = "data";
}