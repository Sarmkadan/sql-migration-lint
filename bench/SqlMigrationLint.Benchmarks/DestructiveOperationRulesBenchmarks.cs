using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BenchmarkDotNet.Attributes;

namespace SqlMigrationLint.Benchmarks;

/// <summary>
/// Measures every rule in <see cref="DestructiveOperationRules.All"/> against migration scripts of
/// 1, 100 and 10,000 statements. The generated scripts contain no destructive statements, so each
/// rule has to scan the whole input (the worst case for its regex).
/// </summary>
[MemoryDiagnoser]
public class DestructiveOperationRulesBenchmarks
{
    /// <summary>
    /// Number of SQL statements in the generated migration script: small, medium and large.
    /// </summary>
    [Params(1, 100, 10_000)]
    public int StatementCount { get; set; }

    /// <summary>
    /// Name of the rule under test, taken from <see cref="DestructiveOperationRules.All"/>.
    /// </summary>
    [ParamsSource(nameof(RuleNames))]
    public string RuleName { get; set; } = string.Empty;

    /// <summary>
    /// Gets the names of all destructive operation rules, used as the <see cref="RuleName"/> parameter values.
    /// </summary>
    public static IEnumerable<string> RuleNames => DestructiveOperationRules.All.Select(rule => rule.Name);

    private ILintRule _rule = null!;
    private IPerFileLintRule _perFileRule = null!;
    private SqlOperation _operation = null!;
    private MigrationFile _file = null!;

    /// <summary>
    /// Builds the script and the rule under test for the current parameter combination.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _rule = DestructiveOperationRules.All.Single(rule => rule.Name == RuleName);
        _perFileRule = (IPerFileLintRule)_rule;

        string script = BuildScript(StatementCount);
        _operation = new SqlOperation { File = "Benchmark.cs", Line = 1, Sql = script };
        _file = new MigrationFile(
            filePath: "Benchmark.cs",
            migrationName: "Benchmark",
            lines: script.Split('\n'),
            upBody: script,
            downBody: null);

        // Guard: the benchmark is only meaningful if the rule scans the full script without matching.
        if (_rule.Evaluate(_operation) is not null)
        {
            throw new InvalidOperationException(
                $"Benchmark script unexpectedly triggered rule '{RuleName}'; the scan would end early.");
        }
    }

    /// <summary>
    /// Runs the rule's regex-based <see cref="ILintRule.Evaluate"/> over the whole script.
    /// </summary>
    /// <returns>The finding, or null when no destructive statement is present (always null here).</returns>
    [Benchmark]
    public LintFinding? Evaluate() => _rule.Evaluate(_operation);

    /// <summary>
    /// Runs the per-file <see cref="IPerFileLintRule.Check"/> path, which strips SQL comments before evaluating.
    /// </summary>
    /// <returns>The number of findings (always zero here).</returns>
    [Benchmark]
    public int CheckFile() => _perFileRule.Check(_file, null).Count();

    private static string BuildScript(int statementCount)
    {
        var sb = new StringBuilder(statementCount * 64);
        for (int i = 0; i < statementCount; i++)
        {
            sb.Append("ALTER TABLE [dbo].[Table").Append(i).Append("] ADD [Column").Append(i)
              .Append("] int NULL;\n");
        }
        return sb.ToString();
    }
}
