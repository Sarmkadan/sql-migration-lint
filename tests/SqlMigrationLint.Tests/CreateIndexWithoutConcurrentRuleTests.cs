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
