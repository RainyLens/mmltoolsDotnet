using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

internal static class ThrowHelper
{
    // Project conventions:
    // - Any code path that needs to throw (especially on hot paths) MUST throw via ThrowHelper.
    //   (Do not use `throw new ...` outside this file.)
    // - Prefer throwing APIs for normal usage (e.g. ParseXxx).
    // - Provide TryXxx variants only where failures are expected/part of control-flow.

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackTraceHidden]
    internal static void ThrowInvalidDataException(string message)
    {
        throw new InvalidDataException(message);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    [StackTraceHidden]
    internal static void ThrowArgumentException(string message, string paramName)
    {
        throw new ArgumentException(message, paramName);
    }
}
