using BenchmarkDotNet.Running;

namespace SqlMigrationLint.Benchmarks;

/// <summary>
/// Entry point. Run with: dotnet run -c Release --project bench/SqlMigrationLint.Benchmarks
/// </summary>
internal static class Program
{
    private static void Main(string[] args) =>
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}
