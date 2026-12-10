using System;
using System.IO;
using System.Text;
using Xunit;

namespace SqlMigrationLint.Tests;

[Collection("ConsoleOut")]
public class ConsoleReportWriterErrorHandlingTests
{
    /// <summary>
    /// A TextWriter that accepts a fixed number of lines and then throws, simulating a closed stdout or broken pipe.
    /// </summary>
    private sealed class FailingAfterTextWriter : TextWriter
    {
        private readonly int _allowedLines;
        private readonly Exception _exception;
        private int _lines;

        public FailingAfterTextWriter(int allowedLines, Exception? exception = null)
        {
            _allowedLines = allowedLines;
            _exception = exception ?? new IOException("Broken pipe");
        }

        public override Encoding Encoding => Encoding.UTF8;

        public override void WriteLine(string? value)
        {
            if (_lines >= _allowedLines)
            {
                throw _exception;
            }

            _lines++;
        }
    }

    private static LintFinding Finding(string rule, LintSeverity severity, string file, int line) =>
        new(rule, severity, "msg", file, line);

    private static LintReport ReportWithFindings(int count)
    {
        var findings = new LintFinding[count];
        for (var i = 0; i < count; i++)
        {
            findings[i] = Finding($"rule-{i}", LintSeverity.Warning, $"M{i}.cs", i + 1);
        }

        return new LintReport(findings, migrationsScanned: count, hasBlockers: false, maxRisk: RiskLevel.Warning);
    }

    private static void WithConsoleOut(TextWriter writer, Action action)
    {
        var originalOut = Console.Out;
        Console.SetOut(writer);
        try
        {
            action();
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void WriteReport_WriterFailsAfterTwoFindings_ThrowsReportWriteExceptionWithCount()
    {
        var report = ReportWithFindings(5);

        using var failing = new FailingAfterTextWriter(allowedLines: 2);
        var ex = Assert.Throws<ReportWriteException>(() =>
            WithConsoleOut(failing, () => new ConsoleReportWriter().WriteReport(report)));

        Assert.Equal(2, ex.PartiallyWrittenFindingCount);
        Assert.IsType<IOException>(ex.InnerException);
        Assert.Contains("2 finding(s)", ex.Message);
    }

    [Fact]
    public void WriteReport_WriterFailsOnFirstLine_ThrowsWithZeroCount()
    {
        var report = ReportWithFindings(3);

        using var failing = new FailingAfterTextWriter(allowedLines: 0);
        var ex = Assert.Throws<ReportWriteException>(() =>
            WithConsoleOut(failing, () => new ConsoleReportWriter().WriteReport(report)));

        Assert.Equal(0, ex.PartiallyWrittenFindingCount);
        Assert.IsType<IOException>(ex.InnerException);
    }

    [Fact]
    public void WriteReport_WriterFailsOnNoIssuesMessage_ThrowsWithZeroCount()
    {
        var report = new LintReport(Array.Empty<LintFinding>(), migrationsScanned: 0, hasBlockers: false, maxRisk: RiskLevel.None);

        using var failing = new FailingAfterTextWriter(allowedLines: 0);
        var ex = Assert.Throws<ReportWriteException>(() =>
            WithConsoleOut(failing, () => new ConsoleReportWriter().WriteReport(report)));

        Assert.Equal(0, ex.PartiallyWrittenFindingCount);
    }

    [Fact]
    public void WriteReport_WriterFails_RestoresConsoleForegroundColor()
    {
        var report = ReportWithFindings(2);
        var originalColor = Console.ForegroundColor;

        using var failing = new FailingAfterTextWriter(allowedLines: 1);
        Assert.Throws<ReportWriteException>(() =>
            WithConsoleOut(failing, () => new ConsoleReportWriter().WriteReport(report)));

        Assert.Equal(originalColor, Console.ForegroundColor);
    }

    [Fact]
    public void WriteReport_NonIoException_IsNotWrappedAndStillRestoresColor()
    {
        var report = ReportWithFindings(1);
        var originalColor = Console.ForegroundColor;

        using var failing = new FailingAfterTextWriter(allowedLines: 0, exception: new InvalidOperationException("boom"));
        var ex = Assert.Throws<InvalidOperationException>(() =>
            WithConsoleOut(failing, () => new ConsoleReportWriter().WriteReport(report)));

        Assert.Equal("boom", ex.Message);
        Assert.Equal(originalColor, Console.ForegroundColor);
    }

    [Fact]
    public void WriteReport_WriterSucceeds_DoesNotThrow()
    {
        var report = ReportWithFindings(3);

        using var captured = new StringWriter();
        var exception = Record.Exception(() =>
            WithConsoleOut(captured, () => new ConsoleReportWriter().WriteReport(report)));

        Assert.Null(exception);
        Assert.Contains("rule-2", captured.ToString());
    }
}
