using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

internal static class ThrowHelper
{
    // Guideline:
    // - Any code path that needs to throw (especially on hot paths) should throw via ThrowHelper.
    // - Keep throw sites out of inlinable methods.

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackTraceHidden]
    internal static void ThrowArgumentException_FourCCMustBe4Chars(string paramName)
    {
        throw new ArgumentException("FourCC must be exactly 4 characters.", paramName);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackTraceHidden]
    internal static void ThrowArgumentException_BufferTooSmall(string message, string paramName)
    {
        throw new ArgumentException(message, paramName);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackTraceHidden]
    internal static void ThrowInvalidDataException(string message)
    {
        throw new InvalidDataException(message);
    }
}
