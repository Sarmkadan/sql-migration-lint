using SqlMigrationLint;
using Xunit;

namespace SqlMigrationLint.Tests;

public sealed class MigrationLinterCancellationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sqlmigrationlint-cancel-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Lint_PreCancelledToken_ThrowsOperationCanceledException()
    {
        WriteMigration("20260101000000_First.cs", "CREATE INDEX IX_First ON Customers (Email);");

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var linter = new MigrationLinter(Array.Empty<ILintRule>());

        Assert.Throws<OperationCanceledException>(() => linter.Lint(_root, cts.Token));
    }

    [Fact]
    public void Lint_CancelledDuringRuleEvaluation_StopsBeforeNextFile()
    {
        WriteMigration("20260101000000_First.cs", "CREATE INDEX IX_First ON Customers (Email);");
        WriteMigration("20260102000000_Second.cs", "CREATE INDEX IX_Second ON Customers (Name);");

        using var cts = new CancellationTokenSource();
        var rule = new CancellingRecordingRule(cts);
        var linter = new MigrationLinter(new ILintRule[] { rule });

        Assert.Throws<OperationCanceledException>(() => linter.Lint(_root, cts.Token));

        // The token must reach the rule, and the runner must not evaluate the second file after cancellation.
        Assert.Equal(1, rule.Invocations);
        Assert.Equal(cts.Token, rule.ReceivedToken);
    }

    private void WriteMigration(string fileName, string upSql)
    {
        var migrations = Path.Combine(_root, "Migrations");
        Directory.CreateDirectory(migrations);
        File.WriteAllText(Path.Combine(migrations, fileName), $$"""
            namespace Example.Migrations
            {
                public partial class Migration : Microsoft.EntityFrameworkCore.Migrations.Migration
                {
                    protected override void Up(MigrationBuilder migrationBuilder)
                    {
                        migrationBuilder.Sql("{{upSql}}");
                    }

                    protected override void Down(MigrationBuilder migrationBuilder)
                    {
                        migrationBuilder.Sql("DROP INDEX IF EXISTS IX;");
                    }
                }
            }
            """);
    }

    private sealed class CancellingRecordingRule : ILintRule
    {
        private readonly CancellationTokenSource _cts;

        public CancellingRecordingRule(CancellationTokenSource cts)
        {
            _cts = cts;
        }

        public int Invocations { get; private set; }

        public CancellationToken ReceivedToken { get; private set; }

        public string Name => "test-cancelling-recorder";
        public string Description => "Test-only rule that cancels the token on its first evaluation.";
        public LintSeverity Severity => LintSeverity.Warning;

        public bool AppliesTo(MigrationOperation operation) => operation is SqlOperation;

        public LintFinding? Evaluate(MigrationOperation operation, CancellationToken cancellationToken = default)
        {
            Invocations++;
            ReceivedToken = cancellationToken;
            _cts.Cancel();
            return null;
        }
    }
}
