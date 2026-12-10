using System.Text.RegularExpressions;

namespace SqlMigrationLint;

internal static class NonConcurrentIndexRule
{
    public static IReadOnlyList<ILintRule> All => [Instance];

    public static readonly NonConcurrentIndexRuleImpl Instance = new();

    internal sealed class NonConcurrentIndexRuleImpl : ILintRule
    {
        private static readonly Regex CreateIndexStatement = new(
            @"\bCREATE\s+(?:(?:UNIQUE|CLUSTERED|NONCLUSTERED)\s+)*INDEX\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex DropIndexStatement = new(
            @"\bDROP\s+INDEX\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // Anchored to the statement start so that identifiers such as "Cluster" in ALTER TABLE are not matched.
        private static readonly Regex ReindexStatement = new(
            @"^\s*REINDEX\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex ClusterStatement = new(
            @"^\s*CLUSTER\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex ConcurrentOption = new(
            @"\bCONCURRENTLY\b|\bONLINE\s*=\s*ON\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public string Name => "non-concurrent-index";
        public string Description => "Detects CREATE INDEX, DROP INDEX, REINDEX, and CLUSTER statements that lack CONCURRENTLY/ONLINE options (table-locking on Postgres).";
        public LintSeverity Severity => LintSeverity.Warning;

        public bool AppliesTo(MigrationOperation operation)
        {
            return operation is SqlOperation;
        }

        public LintFinding? Evaluate(MigrationOperation operation, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (operation is not SqlOperation sqlOperation)
            {
                return null;
            }

            // Skip if inside comments
            var sql = sqlOperation.Sql;
            var trimmedSql = sql.Trim();
            if (trimmedSql.StartsWith("//") || trimmedSql.StartsWith("/*") || trimmedSql.StartsWith("*"))
            {
                return null;
            }

            // Judge each statement on its own, so a CONCURRENTLY/ONLINE option in one statement does not hide another.
            string? firstStatementType = null;
            int offendingCount = 0;
            foreach (var statement in sql.Split(';'))
            {
                string? statementType = ClassifyNonConcurrentStatement(statement);
                if (statementType is null)
                {
                    continue;
                }

                offendingCount++;
                firstStatementType ??= statementType;
            }

            if (firstStatementType is null)
            {
                return null;
            }

            string message = offendingCount == 1
                ? $"Statement '{firstStatementType}' lacks CONCURRENTLY/ONLINE option and will lock the table. Consider adding 'CONCURRENTLY' for PostgreSQL operations."
                : $"Found {offendingCount} index statements lacking CONCURRENTLY/ONLINE option and will lock the table; first is '{firstStatementType}'. Consider adding 'CONCURRENTLY' for PostgreSQL operations.";

            return new LintFinding(
                RuleName: Name,
                Severity: Severity,
                Message: message,
                File: sqlOperation?.File,
                Line: sqlOperation?.Line
            );
        }

        /// <summary>
        /// Returns the index statement type when <paramref name="statement"/> is an index operation without a
        /// CONCURRENTLY/ONLINE option, or null when it is not an index operation or already uses one.
        /// </summary>
        private static string? ClassifyNonConcurrentStatement(string statement)
        {
            if (ConcurrentOption.IsMatch(statement))
            {
                return null;
            }

            if (CreateIndexStatement.IsMatch(statement)) return "CREATE INDEX";
            if (DropIndexStatement.IsMatch(statement)) return "DROP INDEX";
            if (ReindexStatement.IsMatch(statement)) return "REINDEX";
            if (ClusterStatement.IsMatch(statement)) return "CLUSTER";

            return null;
        }
    }
}