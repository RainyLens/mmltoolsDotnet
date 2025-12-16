using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

internal static class ThrowHelper
{
    // Project conventions:
    // - Any code path that needs to throw (especially on hot paths) MUST throw via ThrowHelper.
    //   (Do not use `throw new ...` outside this file.)
    // - Keep throw sites out of inlinable methods.
    // - Prefer throwing APIs for normal usage (e.g. ParseXxx).
    // - Provide TryXxx variants only where failures are expected/part of control-flow
    //   (e.g. scanning, probing, resync). TryXxx should not throw.
    // - Avoid Result<T,E> in this layer unless there's a strong reason; it tends to be infectious.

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
