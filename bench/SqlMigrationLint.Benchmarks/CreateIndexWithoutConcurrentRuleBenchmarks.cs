using System;
using System.Collections.Generic;
using System.Reflection;
using BenchmarkDotNet.Attributes;

namespace SqlMigrationLint.Benchmarks;

/// <summary>
/// Measures detection by the <c>create-index-without-concurrent</c> rule
/// (<c>CreateIndexWithoutConcurrentRule</c>, a private nested class of the internal
/// <c>LockHeavyOperationRules</c>) over scripts of 1, 100 and 10,000 CREATE INDEX statements.
/// </summary>
/// <remarks>
/// The rule consumes structured <see cref="CreateIndexOperation"/> records, not raw SQL text, so each
/// "statement" is one <see cref="CreateIndexOperation"/> whose <see cref="CreateIndexOperation.Options"/>
/// carry the variant under test:
/// <list type="bullet">
/// <item><description><see cref="IndexScriptVariant.Plain"/>: <c>CREATE INDEX</c> with no options (every statement is a finding).</description></item>
/// <item><description><see cref="IndexScriptVariant.Concurrently"/>: <c>CREATE INDEX ... CONCURRENTLY</c> (no findings).</description></item>
/// <item><description><see cref="IndexScriptVariant.MixedCaseWhitespace"/>: the option written as <c>"  ConCurrEntLy\t"</c> (no findings).</description></item>
/// </list>
/// The rule is resolved through reflection in <see cref="GlobalSetup"/> (outside the measured code) because
/// neither the enclosing class nor the rule is visible to this assembly.
/// </remarks>
[MemoryDiagnoser]
public class CreateIndexWithoutConcurrentRuleBenchmarks
{
    private const string RuleId = "create-index-without-concurrent";

    private static readonly string[] ConcurrentlyOptions = ["CONCURRENTLY"];
    private static readonly string[] MixedCaseWhitespaceOptions = ["  ConCurrEntLy\t"];

    /// <summary>
    /// Shape of the generated CREATE INDEX statements.
    /// </summary>
    public enum IndexScriptVariant
    {
        /// <summary>CREATE INDEX without CONCURRENTLY/ONLINE.</summary>
        Plain,

        /// <summary>CREATE INDEX ... CONCURRENTLY.</summary>
        Concurrently,

        /// <summary>CONCURRENTLY written in mixed case with surrounding whitespace.</summary>
        MixedCaseWhitespace,
    }

    /// <summary>
    /// Number of CREATE INDEX statements in the generated script: small, medium and large.
    /// </summary>
    [Params(1, 100, 10_000)]
    public int StatementCount { get; set; }

    /// <summary>
    /// Statement shape under test.
    /// </summary>
    [Params(IndexScriptVariant.Plain, IndexScriptVariant.Concurrently, IndexScriptVariant.MixedCaseWhitespace)]
    public IndexScriptVariant Variant { get; set; }

    private ILintRule _rule = null!;
    private MigrationOperation[] _script = null!;
    private int _expectedFindings;

    /// <summary>
    /// Resolves the rule and builds the script for the current parameter combination, then checks that
    /// the rule reports the expected number of findings so the measurement is meaningful.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _rule = ResolveRule();
        _script = BuildScript(StatementCount, Variant);
        _expectedFindings = Variant == IndexScriptVariant.Plain ? StatementCount : 0;

        int actual = Detect();
        if (actual != _expectedFindings)
        {
            throw new InvalidOperationException(
                $"Rule '{RuleId}' reported {actual} findings for {Variant} x {StatementCount}; expected {_expectedFindings}.");
        }
    }

    /// <summary>
    /// Runs <see cref="ILintRule.AppliesTo"/> and <see cref="ILintRule.Evaluate"/> over every statement in the script.
    /// </summary>
    /// <returns>The number of findings produced.</returns>
    [Benchmark]
    public int Detect() => CountFindings();

    private int CountFindings()
    {
        int findings = 0;
        foreach (MigrationOperation operation in _script)
        {
            if (_rule.AppliesTo(operation) && _rule.Evaluate(operation) is not null)
            {
                findings++;
            }
        }
        return findings;
    }

    private static ILintRule ResolveRule()
    {
        Type holder = typeof(SqlOperation).Assembly.GetType("SqlMigrationLint.LockHeavyOperationRules", throwOnError: true)!;
        var all = (IReadOnlyList<ILintRule>)holder
            .GetProperty("All", BindingFlags.Public | BindingFlags.Static)!
            .GetValue(null)!;

        return all.Single(rule => rule.Name == RuleId);
    }

    private static MigrationOperation[] BuildScript(int statementCount, IndexScriptVariant variant)
    {
        var script = new MigrationOperation[statementCount];
        for (int i = 0; i < statementCount; i++)
        {
            script[i] = new CreateIndexOperation
            {
                File = "Benchmark.cs",
                Line = i + 1,
                Name = $"IX_Table{i}_Column{i}",
                TableName = $"Table{i}",
                Columns = [$"Column{i}"],
                Options = variant switch
                {
                    IndexScriptVariant.Plain => null,
                    IndexScriptVariant.Concurrently => ConcurrentlyOptions,
                    IndexScriptVariant.MixedCaseWhitespace => MixedCaseWhitespaceOptions,
                    _ => throw new ArgumentOutOfRangeException(nameof(variant), variant, null),
                },
            };
        }
        return script;
    }
}
