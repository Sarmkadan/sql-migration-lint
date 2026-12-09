using System.IO;
using Microsoft.Extensions.Logging;

namespace SqlMigrationLint;

/// <summary>
/// Adapter that implements <see cref="IReportWriter"/> by delegating to the existing
/// <see cref="ConsoleReportWriter"/>. This allows the console writer to be
/// used interchangeably with other <see cref="IReportWriter"/> implementations.
/// </summary>
public class ConsoleReportWriterAdapter : IReportWriter
{
    private readonly ConsoleReportWriter _consoleWriter;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsoleReportWriterAdapter"/> class.
    /// </summary>
    /// <param name="logger">The logger forwarded to the underlying <see cref="ConsoleReportWriter"/>. Defaults to a no-op logger.</param>
    public ConsoleReportWriterAdapter(ILogger<ConsoleReportWriter>? logger = null)
    {
        _consoleWriter = new ConsoleReportWriter(logger);
    }

    /// <inheritdoc/>
    public void WriteReport(LintReport report, TextWriter writer)
    {
        // ConsoleReportWriter writes directly to the console; the supplied writer is ignored.
        _consoleWriter.WriteReport(report);
    }
}
