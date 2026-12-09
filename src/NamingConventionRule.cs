using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SqlMigrationLint;

/// <summary>
/// Rule to check for correct object naming conventions in SQL migrations.
/// </summary>
public sealed class NamingConventionRule : ILintRule, IPerFileLintRule
{
    private readonly string _indexPrefix;
    private readonly string _fkPrefix;
    private readonly string _pkPrefix;
    private readonly string _uqPrefix;

    /// <inheritdoc />
    public string Name => "ML102";

    /// <inheritdoc />
    public string Description => "Checks that database objects (indexes, foreign keys, primary keys, unique constraints) follow naming conventions.";

    /// <inheritdoc />
    public LintSeverity Severity => LintSeverity.Warning;

    /// <summary>
    /// Creates the rule with the expected name prefixes for each object kind.
    /// </summary>
    /// <param name="indexPrefix">Required prefix for index names.</param>
    /// <param name="fkPrefix">Required prefix for foreign key constraint names.</param>
    /// <param name="pkPrefix">Required prefix for primary key constraint names.</param>
    /// <param name="uqPrefix">Required prefix for unique constraint names.</param>
    public NamingConventionRule(string indexPrefix = "IX_", string fkPrefix = "FK_", string pkPrefix = "PK_", string uqPrefix = "UQ_")
    {
        _indexPrefix = indexPrefix;
        _fkPrefix = fkPrefix;
        _pkPrefix = pkPrefix;
        _uqPrefix = uqPrefix;
    }

    /// <inheritdoc />
    public bool AppliesTo(MigrationOperation operation) => operation is SqlOperation;

    /// <inheritdoc />
    public LintFinding? Evaluate(MigrationOperation operation, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (operation is not SqlOperation sqlOperation)
        {
            return null;
        }

        var sql = sqlOperation.Sql;

        var indexMatch = Regex.Match(sql, @"CREATE(?: UNIQUE)? INDEX (?:IF NOT EXISTS )?(\w+)", RegexOptions.IgnoreCase);
        if (indexMatch.Success)
        {
            var name = indexMatch.Groups[1].Value;
            if (!name.StartsWith(_indexPrefix, StringComparison.Ordinal))
            {
                return new LintFinding(
                    RuleName: Name,
                    Severity: Severity,
                    Message: $"Index '{name}' does not start with prefix '{_indexPrefix}'.",
                    File: sqlOperation.File,
                    Line: sqlOperation.Line);
            }
        }
        
        var constraintMatches = Regex.Matches(sql, @"CONSTRAINT (\w+) (PRIMARY KEY|FOREIGN KEY|UNIQUE)", RegexOptions.IgnoreCase);
        foreach (Match match in constraintMatches)
        {
            var name = match.Groups[1].Value;
            var type = match.Groups[2].Value.ToUpperInvariant();
            
            string expectedPrefix = type switch
            {
                "PRIMARY KEY" => _pkPrefix,
                "FOREIGN KEY" => _fkPrefix,
                "UNIQUE" => _uqPrefix,
                _ => string.Empty
            };
            
            if (!string.IsNullOrEmpty(expectedPrefix) && !name.StartsWith(expectedPrefix, StringComparison.Ordinal))
            {
                return new LintFinding(
                    RuleName: Name,
                    Severity: Severity,
                    Message: $"{type} constraint '{name}' does not start with prefix '{expectedPrefix}'.",
                    File: sqlOperation.File,
                    Line: sqlOperation.Line);
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the unique rule name used for configuration lookups, identical to <see cref="Name"/>.
    /// </summary>
    string IPerFileLintRule.RuleName => Name;

    /// <summary>
    /// Checks a migration file's Up body for naming convention violations.
    /// </summary>
    /// <param name="file">The parsed migration file to check.</param>
    /// <param name="config">The active lint configuration, or null if none was loaded.</param>
    /// <returns>A collection of lint findings; empty if no violations were found.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="file"/> is null.</exception>
    public IEnumerable<LintFinding> Check(MigrationFile file, LintConfig? config)
    {
        ArgumentNullException.ThrowIfNull(file);

        var sqlOperation = new SqlOperation
        {
            File = file.FilePath,
            Line = 1,
            Sql = SqlCommentStripper.Strip(file.UpBody)
        };

        var finding = Evaluate(sqlOperation);
        if (finding is not null)
        {
            yield return finding;
        }
    }
}
