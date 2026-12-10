using System.Reflection;
using SqlMigrationLint;
using Xunit;

namespace SqlMigrationLint.Tests;

public sealed class CreateIndexWithoutConcurrentRuleTests
{
    private static readonly ILintRule Rule = GetRule();

    [Fact]
    public void Evaluate_CancelledToken_ThrowsOperationCanceledException()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var operation = new CreateIndexOperation
        {
            TableName = "Customers",
            Name = "IX_Customers_Email",
            File = "Migration.cs",
            Line = 1
        };

        Assert.Throws<OperationCanceledException>(() => Rule.Evaluate(operation, cts.Token));
    }

    [Fact]
    public void Evaluate_NotCancelled_ReturnsFinding()
    {
        var operation = new CreateIndexOperation
        {
            TableName = "Customers",
            Name = "IX_Customers_Email",
            File = "Migration.cs",
            Line = 1
        };

        var finding = Rule.Evaluate(operation, CancellationToken.None);

        Assert.NotNull(finding);
        Assert.Equal("create-index-without-concurrent", finding.RuleName);
    }

    [Fact]
    public void NonConcurrentIndex_NonclusteredWithOnlineOn_ReturnsNull()
    {
        var operation = SqlOperationFor(
            "CREATE NONCLUSTERED INDEX IX_Orders_Status ON Orders (Status) WITH (ONLINE = ON);");

        Assert.Null(GetNonConcurrentIndexRule().Evaluate(operation, CancellationToken.None));
    }

    [Fact]
    public void NonConcurrentIndex_ColumnNamedIsOnline_ReturnsFinding()
    {
        var operation = SqlOperationFor(
            "CREATE INDEX \"IX_Users_IsOnline\" ON \"Users\" (\"IsOnline\");");

        var finding = GetNonConcurrentIndexRule().Evaluate(operation, CancellationToken.None);

        Assert.NotNull(finding);
        Assert.Equal("non-concurrent-index", finding.RuleName);
        Assert.Contains("'CREATE INDEX'", finding.Message);
    }

    [Fact]
    public void NonConcurrentIndex_TwoStatementsOnlyOneConcurrent_ReturnsFinding()
    {
        var operation = SqlOperationFor(
            "CREATE INDEX CONCURRENTLY IX_Orders_A ON Orders (A); CREATE INDEX IX_Orders_B ON Orders (B);");

        var finding = GetNonConcurrentIndexRule().Evaluate(operation, CancellationToken.None);

        Assert.NotNull(finding);
        Assert.Contains("'CREATE INDEX'", finding.Message);
        Assert.DoesNotContain("index statements lacking", finding.Message);
    }

    [Fact]
    public void NonConcurrentIndex_TwoNonConcurrentStatements_MessageNamesCount()
    {
        var operation = SqlOperationFor(
            "CREATE INDEX IX_Orders_A ON Orders (A); DROP INDEX IX_Orders_B;");

        var finding = GetNonConcurrentIndexRule().Evaluate(operation, CancellationToken.None);

        Assert.NotNull(finding);
        Assert.Contains("Found 2 index statements", finding.Message);
        Assert.Contains("first is 'CREATE INDEX'", finding.Message);
    }

    [Fact]
    public void NonConcurrentIndex_ClusterSubstringInIdentifier_ReturnsNull()
    {
        var operation = SqlOperationFor(
            "ALTER TABLE \"Orders\" ADD \"Cluster\" integer NULL;");

        Assert.Null(GetNonConcurrentIndexRule().Evaluate(operation, CancellationToken.None));
    }

    private static SqlOperation SqlOperationFor(string sql)
    {
        return new SqlOperation
        {
            Sql = sql,
            File = "Migration.cs",
            Line = 1
        };
    }

    private static ILintRule GetNonConcurrentIndexRule()
    {
        var ruleType = typeof(MigrationLinter).Assembly.GetType(
            "SqlMigrationLint.NonConcurrentIndexRule",
            throwOnError: true)!;
        var instanceField = ruleType.GetField(
            "Instance",
            BindingFlags.Public | BindingFlags.Static)!;

        return Assert.IsAssignableFrom<ILintRule>(instanceField.GetValue(null));
    }

    private static ILintRule GetRule()
    {
        var ruleType = typeof(MigrationLinter).Assembly.GetType(
            "SqlMigrationLint.LockHeavyOperationRules+CreateIndexWithoutConcurrentRule",
            throwOnError: true)!;
        var instanceField = ruleType.GetField(
            "Instance",
            BindingFlags.Public | BindingFlags.Static)!;

        return Assert.IsAssignableFrom<ILintRule>(instanceField.GetValue(null));
    }
}
