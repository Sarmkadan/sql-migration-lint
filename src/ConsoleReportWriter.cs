using System;
using System.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SqlMigrationLint;

/// <summary>
/// Writes lint findings to the console in a human-readable format.
/// Emits structured log events describing the report run; logging is silent unless a logger is supplied.
/// </summary>
public sealed partial class ConsoleReportWriter
{
    private readonly ILogger<ConsoleReportWriter> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsoleReportWriter"/> class.
    /// </summary>
    /// <param name="logger">The logger used for structured events. Defaults to a no-op logger.</param>
    public ConsoleReportWriter(ILogger<ConsoleReportWriter>? logger = null)
    {
        _logger = logger ?? NullLogger<ConsoleReportWriter>.Instance;
    }

    /// <summary>
    /// Writes all findings to the console output with appropriate colors.
    /// </summary>
    /// <param name="report">The lint report to write.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="report"/> is null.</exception>
    /// <exception cref="ReportWriteException">
    /// Thrown when the console output fails with an <see cref="IOException"/> (e.g. closed stdout or broken pipe).
    /// <see cref="ReportWriteException.PartiallyWrittenFindingCount"/> reports how many findings were fully written.
    /// </exception>
    public void WriteReport(LintReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        LogReportStarted(_logger, report.MigrationsScanned);

        var errorCount = 0;
        var warningCount = 0;
        var writtenCount = 0;

        try
        {
            if (report.Findings.Count == 0)
            {
                Console.WriteLine("No issues found. All migrations passed linting.");
            }

            foreach (var finding in report.Findings)
            {
                try
                {
                    Console.ForegroundColor = GetSeverityColor(finding.Severity);
                    Console.WriteLine($"[{finding.Severity}] {finding.RuleName}: {finding.Message} ({finding.File}:{finding.Line ?? 0 })");
                }
                finally
                {
                    RestoreConsoleColor();
                }

                writtenCount++;

                LogFindingDebug(_logger, finding.RuleName, finding.File, finding.Line ?? 0);

                switch (MapToFindingSeverity(finding.Severity))
                {
                    case LintFindingSeverity.Error:
                        errorCount++;
                        break;
                    case LintFindingSeverity.Warning:
                        warningCount++;
                        break;
                }
            }
        }
        catch (IOException ex)
        {
            throw new ReportWriteException(writtenCount, ex);
        }

        LogReportSummary(_logger, errorCount, warningCount);
    }

    /// <summary>
    /// Resets the console foreground color. Failures are ignored: this runs in a <c>finally</c> block,
    /// and when the output stream is already broken the original write error is the one that matters.
    /// </summary>
    private static void RestoreConsoleColor()
    {
        try
        {
            Console.ResetColor();
        }
        catch (IOException)
        {
            // Output is already failing; do not mask the original exception.
        }
    }

    /// <summary>
    /// Maps a <see cref="LintSeverity"/> to the coarse category used for summary counts.
    /// Blockers and dangers count as errors; warnings count as warnings.
    /// </summary>
    private static LintFindingSeverity MapToFindingSeverity(LintSeverity severity)
    {
        return severity switch
        {
            LintSeverity.Blocker => LintFindingSeverity.Error,
            LintSeverity.Danger => LintFindingSeverity.Error,
            LintSeverity.Warning => LintFindingSeverity.Warning,
            _ => LintFindingSeverity.Info
        };
    }

    /// <summary>
    /// Gets the appropriate console color for a given severity level.
    /// </summary>
    /// <param name="severity">The severity level.</param>
    /// <returns>The console color.</returns>
    private static ConsoleColor GetSeverityColor(LintSeverity severity)
    {
        return severity switch
        {
            LintSeverity.Blocker => ConsoleColor.Red,
            LintSeverity.Danger => ConsoleColor.DarkYellow,
            LintSeverity.Warning => ConsoleColor.Yellow,
            _ => ConsoleColor.White
        };
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Lint report started: {FileCount} migration file(s) scanned")]
    private static partial void LogReportStarted(ILogger logger, int fileCount);

    [LoggerMessage(EventId = 2, Level = LogLevel.Debug, Message = "Finding {RuleId} in {File} at line {Line}")]
    private static partial void LogFindingDebug(ILogger logger, string RuleId, string? File, int Line);

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Lint report finished: {ErrorCount} error(s), {WarningCount} warning(s)")]
    private static partial void LogReportSummary(ILogger logger, int ErrorCount, int WarningCount);
}
