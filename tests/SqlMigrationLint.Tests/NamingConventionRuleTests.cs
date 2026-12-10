using SqlMigrationLint;
using Xunit;

namespace SqlMigrationLint.Tests;

public sealed class NamingConventionRuleTests
{
    private static readonly NamingConventionRule Rule = new();

    [Fact]
    public void Evaluate_ConcurrentlyWithQuotedCorrectName_ReturnsNull()
    {
        var operation = new SqlOperation
        {
            File = "Migration.cs",
            Line = 1,
            Sql = "CREATE INDEX CONCURRENTLY \"IX_Orders_Status\" ON \"Orders\" (\"Status\");"
        };

        Assert.Null(Rule.Evaluate(operation));
    }

    [Fact]
    public void Evaluate_SecondIndexHasBadName_FindingNamesSecondIndex()
    {
        var operation = new SqlOperation
        {
            File = "Migration.cs",
            Line = 1,
            Sql = "CREATE INDEX \"IX_Orders_Status\" ON \"Orders\" (\"Status\");\n"
                + "CREATE INDEX \"Orders_Total\" ON \"Orders\" (\"Total\");"
        };

        var finding = Rule.Evaluate(operation);

        Assert.NotNull(finding);
        Assert.Contains("'Orders_Total'", finding!.Message);
        Assert.DoesNotContain("IX_Orders_Status", finding.Message);
    }

    [Fact]
    public void Evaluate_BracketQuotedSqlServerNames_ChecksNameWithoutBrackets()
    {
        var goodOperation = new SqlOperation
        {
            File = "Migration.cs",
            Line = 1,
            Sql = "CREATE UNIQUE INDEX [IX_Customers_Email] ON [dbo].[Customers] ([Email]);"
        };
        var badOperation = new SqlOperation
        {
            File = "Migration.cs",
            Line = 1,
            Sql = "CREATE INDEX [Customers_Email] ON [dbo].[Customers] ([Email]);"
        };

        Assert.Null(Rule.Evaluate(goodOperation));

        var finding = Rule.Evaluate(badOperation);

        Assert.NotNull(finding);
        Assert.Contains("'Customers_Email'", finding!.Message);
    }

    [Fact]
    public void Check_TwoBadIndexes_YieldsOneFindingPerIndex()
    {
        var file = new MigrationFile(
            "Migration.cs",
            "Migration",
            Array.Empty<string>(),
            "CREATE INDEX \"Orders_Status\" ON \"Orders\" (\"Status\"); CREATE INDEX \"Orders_Total\" ON \"Orders\" (\"Total\");",
            null);

        var findings = Rule.Check(file, null).ToList();

        Assert.Equal(2, findings.Count);
        Assert.Contains("'Orders_Status'", findings[0].Message);
        Assert.Contains("'Orders_Total'", findings[1].Message);
    }
}
