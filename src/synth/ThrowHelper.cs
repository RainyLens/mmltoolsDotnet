using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

internal static class ThrowHelper
{
	[DoesNotReturn]
	[MethodImpl(MethodImplOptions.NoInlining)]
	[StackTraceHidden]
	internal static void ThrowArgumentOutOfRangeException(string paramName)
	{
		throw new ArgumentOutOfRangeException(paramName);
	}

	[DoesNotReturn]
	[MethodImpl(MethodImplOptions.NoInlining)]
	[StackTraceHidden]
	internal static void ThrowArgumentException(string message, string paramName)
	{
		throw new ArgumentException(message, paramName);
	}

	[DoesNotReturn]
	[MethodImpl(MethodImplOptions.NoInlining)]
	[StackTraceHidden]
	internal static void ThrowInvalidOperationException(string message)
	{
		throw new InvalidOperationException(message);
	}
}
