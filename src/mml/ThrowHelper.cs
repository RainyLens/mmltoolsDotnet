using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

internal static class ThrowHelper
{
	// Project conventions (align with dls/riff):
	// - Throw via ThrowHelper.
	// - Prefer Parse APIs for normal usage.
	// - Provide Try* only where failures are expected.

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
