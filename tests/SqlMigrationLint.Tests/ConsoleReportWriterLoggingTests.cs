using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Logging;
using Xunit;

namespace SqlMigrationLint.Tests;

[Collection("ConsoleOut")]
public class ConsoleReportWriterLoggingTests
{
    private sealed record LogEntry(LogLevel Level, int EventId, string Message, IReadOnlyDictionary<string, object?> Values);

    private sealed class FakeLogger : ILogger<ConsoleReportWriter>
    {
        public List<LogEntry> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var values = state is IEnumerable<KeyValuePair<string, object?>> kvs
                ? kvs.Where(kv => kv.Key != "{OriginalFormat}").ToDictionary(kv => kv.Key, kv => kv.Value)
                : new Dictionary<string, object?>();

            Entries.Add(new LogEntry(logLevel, eventId.Id, formatter(state, exception), values));
        }
    }

    private static LintFinding Finding(string rule, LintSeverity severity, string file, int line) =>
        new(rule, severity, "msg", file, line);

    private static List<LogEntry> WriteAndCapture(LintReport report, out string consoleOutput)
    {
        var logger = new FakeLogger();
        var originalOut = Console.Out;
        using var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            new ConsoleReportWriter(logger).WriteReport(report);
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        consoleOutput = captured.ToString();
        return logger.Entries;
    }

    [Fact]
    public void WriteReport_AnyReport_LogsStartedWithFileCount()
    {
        var report = new LintReport(Array.Empty<LintFinding>(), migrationsScanned: 7, hasBlockers: false, maxRisk: RiskLevel.None);

        var entries = WriteAndCapture(report, out _);

        var started = Assert.Single(entries, e => e.EventId == 1);
        Assert.Equal(LogLevel.Information, started.Level);
        Assert.Equal(7, started.Values["FileCount"]);
        Assert.Equal(entries[0], started);
    }

    [Fact]
    public void WriteReport_Finding_LogsDebugEventWithRuleFileAndLine()
    {
        var report = new LintReport(
            new[] { Finding("drop-table", LintSeverity.Blocker, "20240101_Init.cs", 42) },
            migrationsScanned: 1, hasBlockers: true, maxRisk: RiskLevel.Blocker);

        var entries = WriteAndCapture(report, out _);

        var finding = Assert.Single(entries, e => e.EventId == 2);
        Assert.Equal(LogLevel.Debug, finding.Level);
        Assert.Equal("drop-table", finding.Values["RuleId"]);
        Assert.Equal("20240101_Init.cs", finding.Values["File"]);
        Assert.Equal(42, finding.Values["Line"]);
    }

    [Fact]
    public void WriteReport_MixedFindings_LogsSummaryWithErrorAndWarningCounts()
    {
        var report = new LintReport(
            new[]
            {
                Finding("drop-table", LintSeverity.Blocker, "A.cs", 1),
                Finding("drop-column", LintSeverity.Danger, "B.cs", 2),
                Finding("missing-where", LintSeverity.Warning, "C.cs", 3),
                Finding("naming", LintSeverity.Warning, "D.cs", 4),
            },
            migrationsScanned: 4, hasBlockers: true, maxRisk: RiskLevel.Blocker);

        var entries = WriteAndCapture(report, out _);

        var summary = Assert.Single(entries, e => e.EventId == 3);
        Assert.Equal(LogLevel.Information, summary.Level);
        Assert.Equal(2, summary.Values["ErrorCount"]);
        Assert.Equal(2, summary.Values["WarningCount"]);
        Assert.Equal(4, entries.Count(e => e.EventId == 2));
        Assert.Equal(entries.Count - 1, entries.IndexOf(summary));
    }

    [Fact]
    public void WriteReport_NoFindings_LogsZeroCountSummaryAndNoFindingEvents()
    {
        var report = new LintReport(Array.Empty<LintFinding>(), migrationsScanned: 0, hasBlockers: false, maxRisk: RiskLevel.None);

        var entries = WriteAndCapture(report, out var output);

        Assert.DoesNotContain(entries, e => e.EventId == 2);
        var summary = Assert.Single(entries, e => e.EventId == 3);
        Assert.Equal(0, summary.Values["ErrorCount"]);
        Assert.Equal(0, summary.Values["WarningCount"]);
        Assert.Contains("No issues found", output);
    }

    [Fact]
    public void WriteReport_NullLogger_DoesNotThrow()
    {
        var report = new LintReport(
            new[] { Finding("drop-table", LintSeverity.Blocker, "A.cs", 1) },
            migrationsScanned: 1, hasBlockers: true, maxRisk: RiskLevel.Blocker);

        var originalOut = Console.Out;
        using var captured = new StringWriter();
        Console.SetOut(captured);
        try
        {
            var exception = Record.Exception(() => new ConsoleReportWriter().WriteReport(report));
            Assert.Null(exception);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }
}
