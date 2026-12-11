using System;
using System.CommandLine;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SqlMigrationLint;

namespace SqlMigrationLint;

/// <summary>
/// Command-line entry point for the migration linter.
/// </summary>
public static class Program
{
    private const string MigrationsFolderName = "Migrations";
    private const string TextFormatName = "text";
    private const string JsonFormatName = "json";
    private const string GitHubFormatName = "github";
    private const string SarifFormatName = "sarif";
    private const string DesignerFileSuffix = ".Designer.cs";
    private const string SnapshotFileNameFragment = "Snapshot";
    private const string CSharpFileSearchPattern = "*.cs";

    /// <summary>
    /// Parses the command line, lints the migrations folder and writes the report.
    /// </summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>The exit code computed from the findings and the <c>--fail-on</c> threshold.</returns>
    public static int Main(string[] args)
    {
        var pathArgument = new Argument<DirectoryInfo>("path", "The path to the migrations folder.")
        {
            Arity = ArgumentArity.ZeroOrOne
        };
        pathArgument.SetDefaultValue(new DirectoryInfo("."));

        var failOnOption = new Option<LintFindingSeverity>("--fail-on", "The severity level at which to exit with error. Allowed values: Info, Warning, Error (default: Error).")
        {
            Arity = ArgumentArity.ExactlyOne
        };
        failOnOption.SetDefaultValue(LintFindingSeverity.Error);

        var jsonOption = new Option<bool>("--json", "Output findings in JSON format.");

        var ignoreOption = new Option<string[]>("--ignore", "Rule IDs to ignore.")
        {
            AllowMultipleArgumentsPerToken = true
        };

        var onlyLatestOption = new Option<int?>("--only-latest", "Lint only the last n migrations.");

        // New format option – supports "text" (default), "json", "github", and "sarif"
        var formatOption = new Option<string>(
            "--format",
            () => TextFormatName,
            $"Output format. Supported values: {TextFormatName}, {JsonFormatName}, {GitHubFormatName}, {SarifFormatName}.");

        var configOption = new Option<string?>("--config", "Path to .sqlmigrationlint.json configuration file.");

        var rootCommand = new RootCommand("Lint EF Core migrations for dangerous operations.");
        rootCommand.AddArgument(pathArgument);
        rootCommand.AddOption(failOnOption);
        rootCommand.AddOption(jsonOption);
        rootCommand.AddOption(ignoreOption);
        rootCommand.AddOption(onlyLatestOption);
        rootCommand.AddOption(formatOption);
        rootCommand.AddOption(configOption);

        int? handlerExitCode = null;
        rootCommand.SetHandler((path, failOnSeverity, json, ignore, onlyLatest, format, configPath) =>
        {
            handlerExitCode = Run(path, failOnSeverity, json, ignore, onlyLatest, format, configPath, Console.Out, Console.Error);
        }, pathArgument, failOnOption, jsonOption, ignoreOption, onlyLatestOption, formatOption, configOption);

        var invocationExitCode = rootCommand.InvokeAsync(args).GetAwaiter().GetResult();
        return handlerExitCode ?? invocationExitCode;
    }

    /// <summary>
    /// Lints the migrations under <paramref name="path"/> and writes the report to <paramref name="stdout"/>.
    /// </summary>
    /// <param name="path">The directory that contains the <c>Migrations</c> folder.</param>
    /// <param name="failOnSeverity">The severity at which the run returns exit code 1.</param>
    /// <param name="json">When true, the report is written as JSON and <paramref name="format"/> is ignored.</param>
    /// <param name="ignore">Rule ids to drop from the findings; matched case-insensitively. May be null.</param>
    /// <param name="onlyLatest">When set, only the last n migration files (ordered by file name) are reported.</param>
    /// <param name="format">The output format: text, json, github or sarif. Unknown values fall back to text.</param>
    /// <param name="configPath">Optional path to a .sqlmigrationlint.json file.</param>
    /// <param name="stdout">Destination for the report.</param>
    /// <param name="stderr">Destination for error messages.</param>
    /// <returns>1 when the folder is missing, the config is invalid, or findings reach <paramref name="failOnSeverity"/>; otherwise 0.</returns>
    internal static int Run(
        DirectoryInfo path,
        LintFindingSeverity failOnSeverity,
        bool json,
        string[] ignore,
        int? onlyLatest,
        string format,
        string? configPath,
        TextWriter stdout,
        TextWriter stderr)
    {
        var migrationsFolder = Path.Combine(path.FullName, MigrationsFolderName);
        if (!Directory.Exists(migrationsFolder))
        {
            stderr.WriteLine($"Migrations folder not found: {migrationsFolder}");
            return 1;
        }

        var migrationFiles = Directory.EnumerateFiles(migrationsFolder, CSharpFileSearchPattern, SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(DesignerFileSuffix, StringComparison.OrdinalIgnoreCase))
            .Where(f => !Path.GetFileName(f).Contains(SnapshotFileNameFragment, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => Path.GetFileName(f))
            .ToArray();

        if (onlyLatest.HasValue)
        {
            migrationFiles = migrationFiles.TakeLast(onlyLatest.Value).ToArray();
        }

        MigrationLinter linter;
        try
        {
            linter = MigrationLinter.CreateDefaultWithGlobalRules(configPath);
        }
        catch (InvalidOperationException ex)
        {
            stderr.WriteLine(ex.Message);
            return 1;
        }

        var report = linter.Lint(path.FullName);

        var selectedFiles = migrationFiles.ToHashSet(StringComparer.Ordinal);
        var ignoredRules = (ignore ?? Array.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var filteredFindings = report.Findings
            .Where(f => !onlyLatest.HasValue || (f.File is not null && selectedFiles.Contains(f.File)))
            .Where(f => !ignoredRules.Contains(f.RuleName))
            .ToArray();

        var maxRisk = filteredFindings
            .Select(f => f.Severity switch
            {
                LintSeverity.Blocker => RiskLevel.Blocker,
                LintSeverity.Danger => RiskLevel.Danger,
                LintSeverity.Warning => RiskLevel.Warning,
                _ => RiskLevel.None
            })
            .DefaultIfEmpty(RiskLevel.None)
            .Max();

        report = new LintReport(
            filteredFindings,
            onlyLatest.HasValue ? migrationFiles.Length : report.MigrationsScanned,
            filteredFindings.Any(f => f.Severity == LintSeverity.Blocker),
            maxRisk);

        var outputFormat = json ? JsonFormatName : format;

        // Choose writer based on format flag
        IReportWriter writer = outputFormat.ToLowerInvariant() switch
        {
            JsonFormatName => new JsonReportWriter(indented: true),
            GitHubFormatName => new GitHubAnnotationsWriter(),
            SarifFormatName => new SarifReportWriter(Directory.GetCurrentDirectory()),
            _ => new ConsoleReportWriterAdapter()
        };

        // Write the report to the console (or appropriate output)
        writer.WriteReport(report, stdout);

        // Compute and return the appropriate exit code
        return report.ComputeExitCode(failOnSeverity);
    }
}
