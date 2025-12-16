using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

internal static class ThrowHelper
{
    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackTraceHidden]
    internal static void ThrowArgumentException_FourCCMustBe4Chars(string paramName)
    {
        throw new ArgumentException("FourCC must be exactly 4 characters.", paramName);
    }
}
