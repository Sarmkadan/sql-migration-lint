using System.Collections.Generic;
using SqlMigrationLint;
using Xunit;

namespace SqlMigrationLint.Tests;

/// <summary>
/// Tests for <see cref="LintReport.ComputeExitCode(LintFindingSeverity)"/>, which maps finding severities onto the
/// <c>--fail-on</c> threshold.
/// </summary>
public sealed class LintReportExitCodeTests
{
    [Theory]
    [InlineData(LintSeverity.Danger, LintFindingSeverity.Error, 1)]
    [InlineData(LintSeverity.Danger, LintFindingSeverity.Warning, 1)]
    [InlineData(LintSeverity.Blocker, LintFindingSeverity.Error, 1)]
    [InlineData(LintSeverity.Warning, LintFindingSeverity.Error, 0)]
    [InlineData(LintSeverity.Warning, LintFindingSeverity.Warning, 1)]
    public void ComputeExitCode_SingleFinding_ComparesMappedSeverityToThreshold(LintSeverity severity, LintFindingSeverity failOn, int expected)
    {
        var report = CreateReport(severity);

        Assert.Equal(expected, report.ComputeExitCode(failOn));
    }

    [Fact]
    public void ComputeExitCode_NoFindings_Returns0()
    {
        var report = CreateReport();

        Assert.Equal(0, report.ComputeExitCode(LintFindingSeverity.Info));
    }

    private static LintReport CreateReport(params LintSeverity[] severities)
    {
        var findings = new List<LintFinding>();
        foreach (var severity in severities)
        {
            findings.Add(new LintFinding("drop-table", severity, "Test finding.", "20261024110000_Test.cs", 1));
        }

        return new LintReport(findings, migrationsScanned: 1, hasBlockers: false, maxRisk: RiskLevel.None);
    }
}
