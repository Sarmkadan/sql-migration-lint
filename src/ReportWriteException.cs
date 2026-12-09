using System;

namespace SqlMigrationLint;

/// <summary>
/// Exception thrown when a report cannot be fully written to its output (for example, a closed stdout or a broken pipe).
/// </summary>
public sealed class ReportWriteException : Exception
{
    /// <summary>
    /// Number of findings that were fully written before the failure occurred.
    /// </summary>
    public int PartiallyWrittenFindingCount { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportWriteException"/> class.
    /// </summary>
    /// <param name="partiallyWrittenFindingCount">The number of findings written before the failure.</param>
    /// <param name="innerException">The underlying I/O error.</param>
    public ReportWriteException(int partiallyWrittenFindingCount, Exception innerException)
        : base($"Failed to write lint report after {partiallyWrittenFindingCount} finding(s): {innerException?.Message}", innerException)
    {
        PartiallyWrittenFindingCount = partiallyWrittenFindingCount;
    }
}
