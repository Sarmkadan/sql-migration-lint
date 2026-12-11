using System;
using System.IO;
using System.Linq;
using Xunit;

namespace SqlMigrationLint.Tests;

/// <summary>
/// Tests for <see cref="DuplicateMigrationVersionRule"/> (ML103), both directly and through
/// <see cref="MigrationLinter.CreateDefaultWithGlobalRules"/> with a configuration file.
/// </summary>
public sealed class DuplicateMigrationVersionRuleTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sqlmigrationlint-ml103-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Evaluate_SameTimestampInDifferentSubfolders_ReportsBothFiles()
    {
        var sales = MigrationAt("Sales", "20240315120000_AddOrder.cs");
        var billing = MigrationAt("Billing", "20240315120000_AddInvoice.cs");

        var findings = DuplicateMigrationVersionRule.Instance.Evaluate(new[] { sales, billing });

        Assert.Equal(2, findings.Count);
        Assert.All(findings, f => Assert.Equal("ML103", f.RuleName));

        var primary = findings.Single(f => f.Message.StartsWith("Multiple migrations share version prefix", StringComparison.Ordinal));
        Assert.Contains("'20240315120000'", primary.Message);
        Assert.Contains("2 files found", primary.Message);

        var secondary = findings.Single(f => f.Message.StartsWith("Duplicate version prefix", StringComparison.Ordinal));
        Assert.Contains(sales.FilePath, secondary.Message);
        Assert.Contains(billing.FilePath, new[] { primary.File, secondary.File });
        Assert.Contains(sales.FilePath, new[] { primary.File, secondary.File });
    }

    [Fact]
    public void Evaluate_DistinctTimestamps_ReturnsNoFindings()
    {
        var first = MigrationAt("", "20240315120000_AddOrder.cs");
        var second = MigrationAt("", "20240315120001_AddInvoice.cs");

        var findings = DuplicateMigrationVersionRule.Instance.Evaluate(new[] { first, second });

        Assert.Empty(findings);
    }

    [Fact]
    public void Evaluate_NonNumericPrefixInDifferentFolders_IsIgnored()
    {
        var first = MigrationAt("Core", "Initial_Create.cs");
        var second = MigrationAt("Billing", "Initial_Create.cs");

        var findings = DuplicateMigrationVersionRule.Instance.Evaluate(new[] { first, second });

        Assert.Empty(findings);
    }

    [Fact]
    public void Evaluate_PrefixWithTrailingLetters_IsNotTreatedAsVersion()
    {
        var first = MigrationAt("Core", "2024abc_Foo.cs");
        var second = MigrationAt("Billing", "2024abc_Bar.cs");

        var findings = DuplicateMigrationVersionRule.Instance.Evaluate(new[] { first, second });

        Assert.Empty(findings);
    }

    [Fact]
    public void Evaluate_NumericPrefixWithoutUnderscore_IsIgnored()
    {
        var first = MigrationAt("Core", "20240315120000.cs");
        var second = MigrationAt("Billing", "20240315120000.cs");

        var findings = DuplicateMigrationVersionRule.Instance.Evaluate(new[] { first, second });

        Assert.Empty(findings);
    }

    [Fact]
    public void Lint_DuplicateTimestampWithDefaultConfig_ReportsBlockerFinding()
    {
        WriteMigration("Sales", "20240315120000_AddOrder.cs");
        WriteMigration("Billing", "20240315120000_AddInvoice.cs");

        var report = MigrationLinter.CreateDefaultWithGlobalRules().Lint(_root);

        var findings = report.Findings.Where(f => f.RuleName == "ML103").ToArray();
        Assert.Equal(2, findings.Length);
        Assert.All(findings, f => Assert.Equal(LintSeverity.Blocker, f.Severity));
    }

    [Fact]
    public void Lint_DuplicateTimestampWithConfiguredWarning_ReportsWarningFinding()
    {
        WriteMigration("Sales", "20240315120000_AddOrder.cs");
        WriteMigration("Billing", "20240315120000_AddInvoice.cs");
        var configPath = Path.Combine(_root, ".sqlmigrationlint.json");
        File.WriteAllText(configPath, """{ "rules": { "ML103": "warning" } }""");

        var report = MigrationLinter.CreateDefaultWithGlobalRules(configPath).Lint(_root);

        var findings = report.Findings.Where(f => f.RuleName == "ML103").ToArray();
        Assert.Equal(2, findings.Length);
        Assert.All(findings, f => Assert.Equal(LintSeverity.Warning, f.Severity));
    }

    [Fact]
    public void Lint_DuplicateTimestampWithConfiguredOff_ReportsNoFindings()
    {
        WriteMigration("Sales", "20240315120000_AddOrder.cs");
        WriteMigration("Billing", "20240315120000_AddInvoice.cs");
        var configPath = Path.Combine(_root, ".sqlmigrationlint.json");
        File.WriteAllText(configPath, """{ "rules": { "ML103": "off" } }""");

        var report = MigrationLinter.CreateDefaultWithGlobalRules(configPath).Lint(_root);

        Assert.DoesNotContain(report.Findings, f => f.RuleName == "ML103");
    }

    private static MigrationFile MigrationAt(string subfolder, string fileName)
    {
        return new MigrationFile(
            Path.Combine("Migrations", subfolder, fileName),
            Path.GetFileNameWithoutExtension(fileName),
            Array.Empty<string>(),
            upBody: null,
            downBody: null);
    }

    private void WriteMigration(string subfolder, string fileName)
    {
        var directory = Path.Combine(_root, "Migrations", subfolder);
        Directory.CreateDirectory(directory);

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var className = stem.Substring(stem.IndexOf('_') + 1);
        var content = $$"""
            using Microsoft.EntityFrameworkCore.Migrations;

            #nullable disable

            namespace Shop.Migrations
            {
                [Migration("{{stem}}")]
                public partial class {{className}} : Migration
                {
                    protected override void Up(MigrationBuilder migrationBuilder)
                    {
                        migrationBuilder.Sql("SELECT 1;");
                    }

                    protected override void Down(MigrationBuilder migrationBuilder)
                    {
                    }
                }
            }
            """;

        File.WriteAllText(Path.Combine(directory, fileName), content);
    }
}
