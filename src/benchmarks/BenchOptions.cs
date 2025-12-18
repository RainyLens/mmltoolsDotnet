namespace mmltools.benchmarks;

internal static class BenchOptions
{
	// NOTE: BenchmarkDotNet runs benchmarks in a separate process.
	// Any in-proc flag set in Program.cs won't automatically carry over.
	// We bridge custom options via environment variables which are inherited
	// by the benchmark process.
	private const string EnableStatsEnvVar = "MMLTOOLS_BENCH_STATS";
	private static int _enableStats = -1; // -1 = unknown, 0 = false, 1 = true

	public static bool EnableStats
	{
		get
		{
			if (_enableStats >= 0)
			{
				return _enableStats == 1;
			}

			string? v = Environment.GetEnvironmentVariable(EnableStatsEnvVar);
			if (string.Equals(v, "1", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(v, "true", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(v, "yes", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(v, "on", StringComparison.OrdinalIgnoreCase))
			{
				_enableStats = 1;
				return true;
			}

			_enableStats = 0;
			return false;
		}
		set
		{
			_enableStats = value ? 1 : 0;
			Environment.SetEnvironmentVariable(EnableStatsEnvVar, value ? "1" : "0");
		}
	}
}
