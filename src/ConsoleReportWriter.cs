using System;
using System.IO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SqlMigrationLint;

/// <summary>
/// Writes lint findings to the console in a human-readable format.
/// </summary>
/// <remarks>
/// <para>
/// <b>Output format.</b> Each finding is written on its own line as
/// <c>[Severity] RuleName: Message (File:Line)</c>, where <c>Line</c> is printed as <c>0</c> when it is unknown.
/// When the report has no findings, a single line <c>No issues found. All migrations passed linting.</c> is written instead.
/// The writer does not print a summary line; error and warning totals are only emitted as log events.
/// </para>
/// <para>
/// <b>Color usage.</b> Each finding line is colored by its <see cref="LintSeverity"/>:
/// <c>Blocker</c> is red, <c>Danger</c> is dark yellow, <c>Warning</c> is yellow, and any other value is white.
/// The console foreground color is reset after every line, even when writing fails.
/// Colors are applied through <see cref="System.Console.ForegroundColor"/> without checking whether standard output
/// is a terminal, so redirected output may contain color control sequences depending on the runtime.
/// </para>
/// <para>
/// <b>Exit codes.</b> This writer does not set an exit code and does not call <see cref="System.Environment.Exit(int)"/>.
/// The CLI computes the exit code separately with <see cref="LintReport.ComputeExitCode(LintFindingSeverity)"/>
/// using <c>--fail-on</c>: <c>0</c> when no finding reaches the threshold, <c>1</c> otherwise.
/// </para>
/// <para>
/// <b>Errors.</b> An <see cref="IOException"/> while writing (for example, a closed stdout or a broken pipe)
/// is rethrown as <see cref="ReportWriteException"/>, which reports how many findings were written.
/// </para>
/// <para>
/// <b>Logging.</b> Structured events are emitted for the start of the run, each finding (Debug level),
/// and the final error and warning totals. Logging is silent unless a logger is supplied.
/// </para>
/// <para>
/// <b>Thread safety.</b> An instance holds only a read-only logger reference and no per-call state, so it can be shared.
/// <see cref="WriteReport(LintReport)"/> is not synchronized: the target <see cref="System.Console"/> and its
/// <c>ForegroundColor</c> are process-wide, so concurrent calls can interleave lines and colors.
/// Serialize calls if they may run in parallel.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var report = MigrationLinter.CreateDefault().Lint("Migrations");
/// var writer = new ConsoleReportWriter();
///
/// writer.WriteReport(report);
///
/// // Exit 1 if any Error-level finding exists, mirroring the default --fail-on Error.
/// int exitCode = report.ComputeExitCode(LintFindingSeverity.Error);
/// </code>
/// </example>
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
    /// Writes all findings in the report to the console, one line per finding, colored by severity.
    /// Findings are written in the order they appear in <see cref="LintReport.Findings"/>.
    /// When there are no findings, writes a single status line instead. Does not set an exit code.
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
