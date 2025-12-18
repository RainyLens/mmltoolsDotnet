using System;
using System.Collections.Generic;
using BenchmarkDotNet.Running;
using mmltools.benchmarks;

var filtered = new List<string>(args.Length);
for (int i = 0; i < args.Length; i++)
{
	string a = args[i];
	if (a.Equals("--stats", StringComparison.OrdinalIgnoreCase))
	{
		// Propagate to the benchmark process via environment variable.
		BenchOptions.EnableStats = true;
		continue;
	}
	filtered.Add(a);
}

BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(filtered.ToArray());
