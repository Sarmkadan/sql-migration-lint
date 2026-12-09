using System;
using System.Collections.Generic;
using System.IO;
using BenchmarkDotNet.Attributes;

namespace SqlMigrationLint.Benchmarks;

/// <summary>
/// Measures <see cref="BaselineStore.LoadBaseline(string)"/> and <see cref="BaselineStore.WriteBaseline(string, LintReport, bool)"/>
/// for baselines of 10, 1,000 and 50,000 fingerprinted findings. Every finding has a unique file path, so each
/// entry produces a distinct fingerprint and the baseline holds exactly <see cref="EntryCount"/> entries.
/// Files are written to a temporary directory created in <see cref="GlobalSetup"/> and removed in <see cref="GlobalCleanup"/>.
/// </summary>
[MemoryDiagnoser]
public class BaselineStoreBenchmarks
{
    /// <summary>
    /// Number of findings (and therefore baseline fingerprints): small, medium and large.
    /// </summary>
    [Params(10, 1_000, 50_000)]
    public int EntryCount { get; set; }

    private string _tempDirectory = string.Empty;
    private string _baselinePath = string.Empty;
    private string _savePath = string.Empty;
    private LintReport _report = null!;

    /// <summary>
    /// Creates the temporary directory, builds the report for the current <see cref="EntryCount"/>,
    /// and writes the baseline file that the load benchmark reads.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "sqlml-baseline-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);

        _baselinePath = Path.Combine(_tempDirectory, "baseline.json");
        _savePath = Path.Combine(_tempDirectory, "saved-baseline.json");

        var findings = new List<LintFinding>(EntryCount);
        for (int i = 0; i < EntryCount; i++)
        {
            findings.Add(new LintFinding(
                RuleName: "drop-table",
                Severity: LintSeverity.Warning,
                Message: "Benchmark finding",
                File: $"Migrations/M{i:D6}.cs",
                Line: 1));
        }

        _report = new LintReport(findings, migrationsScanned: EntryCount, hasBlockers: false, maxRisk: RiskLevel.Warning);

        // Seed the baseline that LoadBaseline reads; it is not part of the measured work.
        BaselineStore.WriteBaseline(_baselinePath, _report);
    }

    /// <summary>
    /// Removes the temporary directory and everything written into it.
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    /// <summary>
    /// Reads and deserializes the baseline file holding <see cref="EntryCount"/> fingerprints.
    /// </summary>
    /// <returns>The set of loaded fingerprints.</returns>
    [Benchmark]
    public IReadOnlySet<string> Load() => BaselineStore.LoadBaseline(_baselinePath);

    /// <summary>
    /// Fingerprints and serializes <see cref="EntryCount"/> findings, then atomically replaces the baseline file.
    /// </summary>
    [Benchmark]
    public void Save() => BaselineStore.WriteBaseline(_savePath, _report);
}
