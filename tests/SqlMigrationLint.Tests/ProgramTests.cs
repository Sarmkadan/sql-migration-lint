using System;
using System.IO;
using System.Text;
using SqlMigrationLint;
using Xunit;

namespace SqlMigrationLint.Tests;

/// <summary>
/// Tests for the CLI entry point <see cref="Program.Run"/>: migration files are written to a temp folder and the
/// exit code, stdout and stderr are asserted. Output formats other than text are used so that the report goes to
/// the supplied writer rather than straight to the console.
/// </summary>
public sealed class ProgramTests : IDisposable
{
    private const string BlockerRuleId = "drop-table";
    private const string WarningRuleId = "ML100";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sqlmigrationlint-program-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Run_MissingMigrationsFolder_Returns1AndWritesMessageToStderr()
    {
        Directory.CreateDirectory(_root);

        var (exitCode, stdout, stderr) = Invoke(_root);

        Assert.Equal(1, exitCode);
        Assert.Contains("Migrations folder not found", stderr);
        Assert.Empty(stdout);
    }

    [Fact]
    public void Run_InvalidConfigFile_Returns1AndListsValidRuleIds()
    {
        WriteMigration("20261024110000_CreateNotes", "CREATE TABLE \"Notes\" (\"Id\" integer PRIMARY KEY);", downBody: "DROP TABLE \"Notes\";");
        var configPath = Path.Combine(_root, ".sqlmigrationlint.json");
        File.WriteAllText(configPath, "{ \"rules\": { \"not-a-real-rule\": \"warning\" } }");

        var (exitCode, _, stderr) = Invoke(_root, configPath: configPath);

        Assert.Equal(1, exitCode);
        Assert.Contains("not-a-real-rule", stderr);
        Assert.Contains("Valid rule ids:", stderr);
        Assert.Contains(BlockerRuleId, stderr);
    }

    [Fact]
    public void Run_WarningOnly_FailOnWarning_Returns1()
    {
        WriteWarningOnlyMigration();

        var (exitCode, _, _) = Invoke(_root, failOn: LintFindingSeverity.Warning);

        Assert.Equal(1, exitCode);
    }

    [Fact]
    public void Run_WarningOnly_DefaultFailOn_Returns0()
    {
        WriteWarningOnlyMigration();

        var (exitCode, _, _) = Invoke(_root);

        Assert.Equal(0, exitCode);
    }

    [Fact]
    public void Run_BlockerFinding_NotIgnored_Returns1()
    {
        WriteBlockerMigration();

        var (exitCode, _, _) = Invoke(_root);

        Assert.Equal(1, exitCode);
    }

    [Fact]
    public void Run_WarningFinding_IgnoredWithDifferentCase_RemovesFindingAndReturns0()
    {
        WriteWarningOnlyMigration();

        var (controlExitCode, controlStdout, _) = Invoke(_root, failOn: LintFindingSeverity.Warning);
        var (exitCode, stdout, _) = Invoke(_root, failOn: LintFindingSeverity.Warning, ignore: new[] { "ml100" });

        Assert.Equal(1, controlExitCode);
        Assert.Contains("::warning", controlStdout);
        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("::warning", stdout);
    }

    [Fact]
    public void Run_FormatGithubWithoutJson_WritesAnnotations()
    {
        WriteBlockerMigration();

        var (_, stdout, _) = Invoke(_root, format: "github");

        Assert.Contains("::error", stdout);
    }

    [Fact]
    public void Run_JsonFlagWithGithubFormat_JsonFormatWins()
    {
        WriteBlockerMigration();

        var (_, stdout, _) = Invoke(_root, json: true, format: "github");

        Assert.StartsWith("{", stdout.TrimStart());
        Assert.DoesNotContain("::error", stdout);
    }

    private (int ExitCode, string Stdout, string Stderr) Invoke(
        string root,
        bool json = false,
        string format = "github",
        LintFindingSeverity failOn = LintFindingSeverity.Error,
        string[]? ignore = null,
        string? configPath = null)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exitCode = Program.Run(
            new DirectoryInfo(root),
            failOn,
            json,
            ignore ?? Array.Empty<string>(),
            onlyLatest: null,
            format,
            configPath,
            stdout,
            stderr);

        return (exitCode, stdout.ToString(), stderr.ToString());
    }

    private void WriteBlockerMigration()
    {
        WriteMigration("20261024110000_DropLegacyAudit", "DROP TABLE \"LegacyAudit\";", downBody: "CREATE TABLE \"LegacyAudit\" (\"Id\" integer PRIMARY KEY);");
    }

    private void WriteWarningOnlyMigration()
    {
        // An empty Down body on a non-empty Up is reported by ML100, which is a warning.
        WriteMigration("20261024110000_CreateNotes", "CREATE TABLE \"Notes\" (\"Id\" integer PRIMARY KEY);", downBody: string.Empty);
    }

    private string WriteMigration(string fileName, string upSql, string downBody)
    {
        var migrationsFolder = Path.Combine(_root, "Migrations");
        Directory.CreateDirectory(migrationsFolder);

        var className = fileName.Substring(fileName.IndexOf('_') + 1);
        var sb = new StringBuilder();
        sb.AppendLine("using Microsoft.EntityFrameworkCore.Migrations;");
        sb.AppendLine();
        sb.AppendLine("namespace Sarmkadan.Orders.Migrations");
        sb.AppendLine("{");
        sb.AppendLine($"    public partial class {className} : Migration");
        sb.AppendLine("    {");
        sb.AppendLine("        protected override void Up(MigrationBuilder migrationBuilder)");
        sb.AppendLine("        {");
        sb.AppendLine("            migrationBuilder.Sql(@\"");
        sb.AppendLine("                " + upSql);
        sb.AppendLine("            \");");
        sb.AppendLine("        }");
        sb.AppendLine();
        sb.AppendLine("        protected override void Down(MigrationBuilder migrationBuilder)");
        sb.AppendLine("        {");
        if (downBody.Length > 0)
        {
            sb.AppendLine("            migrationBuilder.Sql(\"" + downBody.Replace("\"", "\\\"") + "\");");
        }
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        var path = Path.Combine(migrationsFolder, fileName + ".cs");
        File.WriteAllText(path, sb.ToString());
        return path;
    }
}
