using BenchmarkDotNet.Running;
using Zenze.Benchmarks;

BenchmarkSwitcher.FromAssembly(typeof(Row).Assembly).Run(args);
