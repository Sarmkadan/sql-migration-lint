using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SqlMigrationLint;

/// <summary>
/// Serialises a <see cref="LintReport"/> as a SARIF 2.1.0 log and writes it to a <see cref="TextWriter"/>.
/// </summary>
public class SarifReportWriter : IReportWriter
{
    private const string SarifVersion = "2.1.0";
    private const string SarifSchemaUri = "https://json-schema.org/sarif-2.1.0.json";
    private const string ToolName = "sql-migration-lint";
    private const string ToolInformationUri = "https://github.com/Sarmkadan/sql-migration-lint";
    private const string SourceRootId = "%SRCROOT%";
    private static readonly char[] PathSeparators = { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };

    private readonly string? _baseDirectory;

    /// <summary>
    /// Creates a writer that emits artifact URIs as absolute <c>file://</c> URIs.
    /// </summary>
    public SarifReportWriter()
        : this(null)
    {
    }

    /// <summary>
    /// Creates a writer that emits artifact URIs relative to <paramref name="baseDirectory"/>
    /// with <c>uriBaseId</c> <c>%SRCROOT%</c>, as GitHub code scanning requires to map results to repository files.
    /// Files outside the base directory keep an absolute <c>file://</c> URI.
    /// </summary>
    /// <param name="baseDirectory">Directory that is the source root of the repository. Relative paths are resolved against the current directory. Null keeps absolute URIs.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="baseDirectory"/> is empty or contains invalid path characters.</exception>
    public SarifReportWriter(string? baseDirectory)
    {
        _baseDirectory = baseDirectory is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory));
    }

    /// <inheritdoc/>
    public void WriteReport(LintReport report, TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(writer);

        var ruleIds = report.Findings
            .Select(f => f.RuleName)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var ruleIndexes = ruleIds
            .Select((id, index) => (id, index))
            .ToDictionary(t => t.id, t => t.index, StringComparer.Ordinal);

        // "$schema" is not a valid C# identifier, so the log is built as a dictionary.
        var log = new Dictionary<string, object?>
        {
            ["$schema"] = SarifSchemaUri,
            ["version"] = SarifVersion,
            ["runs"] = new[]
            {
                new
                {
                    tool = new
                    {
                        driver = new
                        {
                            name = ToolName,
                            version = GetToolVersion(),
                            informationUri = ToolInformationUri,
                            rules = ruleIds.Select(id => new { id }).ToArray()
                        }
                    },
                    results = report.Findings
                        .Select(f => ToResult(f, ruleIndexes[f.RuleName]))
                        .ToArray(),
                    originalUriBaseIds = _baseDirectory is null ? null : new Dictionary<string, object>
                    {
                        [SourceRootId] = new { uri = new Uri(_baseDirectory + Path.DirectorySeparatorChar).AbsoluteUri }
                    }
                }
            }
        };

        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        writer.WriteLine(JsonSerializer.Serialize(log, options));
    }

    private object ToResult(LintFinding finding, int ruleIndex)
    {
        return new
        {
            ruleId = finding.RuleName,
            ruleIndex,
            level = MapSeverityToLevel(finding.Severity),
            message = new { text = finding.Message },
            locations = finding.File is null ? null : new[]
            {
                new
                {
                    physicalLocation = new
                    {
                        artifactLocation = ToArtifactLocation(finding.File),
                        region = finding.Line is >= 1 ? new { startLine = finding.Line.Value } : null
                    }
                }
            }
        };
    }

    private static string MapSeverityToLevel(LintSeverity severity)
    {
        return severity switch
        {
            LintSeverity.Blocker => "error",
            LintSeverity.Danger => "error",
            LintSeverity.Warning => "warning",
            _ => "note"
        };
    }

    private object ToArtifactLocation(string file)
    {
        if (_baseDirectory is null)
        {
            return new { uri = ToArtifactUri(file) };
        }

        // Relative paths resolve against the current directory, the same place the linter reads them from.
        var fullPath = Path.GetFullPath(file);
        var relativePath = Path.GetRelativePath(_baseDirectory, fullPath);
        var segments = relativePath.Split(PathSeparators);

        if (Path.IsPathRooted(relativePath) || segments[0] == "..")
        {
            // Outside the source root (or on another drive): GitHub cannot map it, so keep the absolute file URI.
            return new { uri = new Uri(fullPath).AbsoluteUri };
        }

        // Each segment is escaped separately so the separators stay as '/' while spaces and non-ASCII are encoded.
        var uri = string.Join('/', segments.Select(segment => Uri.EscapeDataString(segment)));
        return new { uri, uriBaseId = SourceRootId };
    }

    private static string ToArtifactUri(string file)
    {
        // Rooted paths become file:// URIs; relative paths are emitted as relative references with forward slashes.
        return Path.IsPathRooted(file)
            ? new Uri(file).AbsoluteUri
            : file.Replace('\\', '/');
    }

    private static string GetToolVersion()
    {
        return typeof(SarifReportWriter).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
