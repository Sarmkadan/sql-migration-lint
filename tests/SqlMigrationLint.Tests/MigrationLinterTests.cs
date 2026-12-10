using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace SqlMigrationLint.Tests;

/// <summary>
/// Tests for <see cref="MigrationLinter.CreateDefault"/> and the built-in rule registry, run against real migration
/// files in a temporary directory.
/// </summary>
public sealed class MigrationLinterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sqlmigrationlint-linter-" + Guid.NewGuid().ToString("N"));

    public MigrationLinterTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Migrations"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void CreateDefault_CreateIndexWithoutConcurrently_ReportsNonConcurrentIndexExactlyOnce()
    {
        WriteMigration();

        var report = MigrationLinter.CreateDefault().Lint(_root);

        var findings = report.Findings.Where(f => f.RuleName == "non-concurrent-index").ToArray();
        Assert.Single(findings);
    }

    [Fact]
    public void PerOperationRules_RuleNames_AreDistinct()
    {
        var registryType = typeof(MigrationLinter).Assembly.GetType("SqlMigrationLint.LintRuleRegistry", throwOnError: true)!;
        var rules = (IReadOnlyList<ILintRule>)registryType
            .GetProperty("PerOperationRules", BindingFlags.Public | BindingFlags.Static)!
            .GetValue(null)!;

        var names = rules.Select(rule => rule.Name).ToArray();

        Assert.Equal(names.Length, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>
    /// Writes one migration whose <c>Up</c> creates an index without CONCURRENTLY. The <c>Down</c> uses
    /// CONCURRENTLY so that it does not add a second <c>non-concurrent-index</c> finding.
    /// </summary>
    private void WriteMigration()
    {
        const string content = """
            using Microsoft.EntityFrameworkCore.Migrations;

            #nullable disable

            namespace Shop.Migrations
            {
                [Migration("20261210120000_AddOrderStatusIndex")]
                public partial class AddOrderStatusIndex : Migration
                {
                    protected override void Up(MigrationBuilder migrationBuilder)
                    {
                        migrationBuilder.Sql(@"CREATE INDEX ""IX_Orders_Status"" ON ""Orders"" (""Status"");");
                    }

                    protected override void Down(MigrationBuilder migrationBuilder)
                    {
                        migrationBuilder.Sql(@"DROP INDEX CONCURRENTLY IF EXISTS ""IX_Orders_Status"";", suppressTransaction: true);
                    }
                }
            }
            """;

        File.WriteAllText(Path.Combine(_root, "Migrations", "20261210120000_AddOrderStatusIndex.cs"), content);
    }
}
