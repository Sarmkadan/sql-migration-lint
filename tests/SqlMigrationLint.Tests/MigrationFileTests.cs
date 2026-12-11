using System;
using System.IO;
using Xunit;

namespace SqlMigrationLint.Tests;

public sealed class MigrationFileTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "sqlmigrationlint-tests-" + Guid.NewGuid().ToString("N"));

    public MigrationFileTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void TryParse_UpAndDownSections_ExtractsBothBodies()
    {
        string path = WriteMigration("""
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace App.Migrations;

            public partial class AddUsers : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.CreateTable(name: "Users");
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.DropTable(name: "Users");
                }
            }
            """);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.NotNull(migration);
        Assert.Equal("AddUsers", migration.MigrationName);
        Assert.Equal(path, migration.FilePath);
        Assert.NotNull(migration.UpBody);
        Assert.Contains("CreateTable", migration.UpBody);
        Assert.DoesNotContain("DropTable", migration.UpBody);
        Assert.NotNull(migration.DownBody);
        Assert.Contains("DropTable", migration.DownBody);
        Assert.DoesNotContain("CreateTable", migration.DownBody);
    }

    [Fact]
    public void TryParse_UpOnly_ReturnsNullDownBody()
    {
        string path = WriteMigration("""
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace App.Migrations;

            public partial class AddIndex : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.CreateIndex(name: "IX_Users_Email", table: "Users", column: "Email");
                }
            }
            """);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.NotNull(migration);
        Assert.Equal("AddIndex", migration.MigrationName);
        Assert.NotNull(migration.UpBody);
        Assert.Contains("CreateIndex", migration.UpBody);
        Assert.Null(migration.DownBody);
    }

    [Fact]
    public void TryParse_EmptyFile_ReturnsNull()
    {
        string path = WriteMigration(string.Empty);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.Null(migration);
    }

    [Fact]
    public void TryParse_UnbalancedBraceInVerbatimString_ExtractsBothBodies()
    {
        string path = WriteMigration("""
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace App.Migrations;

            public partial class VerbatimBrace : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.Sql(@"SELECT '{' AS Marker");
                    migrationBuilder.CreateTable(name: "Users");
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.DropTable(name: "Users");
                }
            }
            """);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.NotNull(migration);
        Assert.NotNull(migration.UpBody);
        Assert.Contains("Marker", migration.UpBody);
        Assert.Contains("CreateTable", migration.UpBody);
        Assert.DoesNotContain("DropTable", migration.UpBody);
        Assert.NotNull(migration.DownBody);
        Assert.Contains("DropTable", migration.DownBody);
        Assert.DoesNotContain("CreateTable", migration.DownBody);
    }

    [Fact]
    public void TryParse_InterpolatedStringWithEscapedBraces_ExtractsBothBodies()
    {
        string path = WriteMigration("""
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace App.Migrations;

            public partial class InterpolatedBrace : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    var table = "Users";
                    migrationBuilder.Sql($"SELECT '{{' AS Marker FROM {table}");
                    migrationBuilder.CreateTable(name: "Orders");
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.DropTable(name: "Orders");
                }
            }
            """);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.NotNull(migration);
        Assert.NotNull(migration.UpBody);
        Assert.Contains("CreateTable", migration.UpBody);
        Assert.DoesNotContain("DropTable", migration.UpBody);
        Assert.NotNull(migration.DownBody);
        Assert.Contains("DropTable", migration.DownBody);
        Assert.DoesNotContain("CreateTable", migration.DownBody);
    }

    [Fact]
    public void TryParse_ExpressionBodiedUpWithBlockDown_DoesNotBleedIntoDown()
    {
        string path = WriteMigration("""
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace App.Migrations;

            public partial class ExpressionBodied : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder) =>
                    migrationBuilder.Sql("SELECT 1");

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.DropTable(name: "Users");
                }
            }
            """);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.NotNull(migration);
        // Known limitation: ExtractBody drops the lines holding the expression, so UpBody is empty.
        Assert.Equal(string.Empty, migration.UpBody);
        Assert.NotNull(migration.DownBody);
        Assert.Contains("DropTable", migration.DownBody);
        Assert.DoesNotContain("Sql", migration.DownBody);
    }

    [Fact]
    public void TryParse_BraceOnSignatureLine_ExtractsBothBodies()
    {
        string path = WriteMigration("""
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace App.Migrations;

            public partial class SameLineBrace : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder) {
                    migrationBuilder.CreateTable(name: "Users");
                }

                protected override void Down(MigrationBuilder migrationBuilder) {
                    migrationBuilder.DropTable(name: "Users");
                }
            }
            """);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.NotNull(migration);
        Assert.NotNull(migration.UpBody);
        Assert.Contains("CreateTable", migration.UpBody);
        Assert.DoesNotContain("DropTable", migration.UpBody);
        Assert.NotNull(migration.DownBody);
        Assert.Contains("DropTable", migration.DownBody);
        Assert.DoesNotContain("CreateTable", migration.DownBody);
    }

    [Fact]
    public void TryParse_FileScopedNamespaceWithNestedLambdaBraces_ExtractsBothBodies()
    {
        string path = WriteMigration("""
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace App.Migrations;

            public partial class FileScoped : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.CreateTable(
                        name: "Users",
                        columns: table => new { Id = table.Column<int>(nullable: false) });
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.DropTable(name: "Users");
                }
            }
            """);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.NotNull(migration);
        Assert.Equal("FileScoped", migration.MigrationName);
        Assert.NotNull(migration.UpBody);
        Assert.Contains("CreateTable", migration.UpBody);
        Assert.NotNull(migration.DownBody);
        Assert.Contains("DropTable", migration.DownBody);
        Assert.DoesNotContain("CreateTable", migration.DownBody);
    }

    [Fact]
    public void TryParse_MigrationBaseOnContinuationLine_ReturnsNull()
    {
        // Known limitation: IsMigration only matches ": Migration" when it shares a line with "partial class <Name>".
        string path = WriteMigration("""
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace App.Migrations;

            public partial class LineBreak
                : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.CreateTable(name: "Users");
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.DropTable(name: "Users");
                }
            }
            """);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.Null(migration);
    }

    [Fact]
    public void TryParse_NoMigrationAttribute_StillExtractsBodies()
    {
        string path = WriteMigration("""
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace App.Migrations;

            public partial class NoAttribute : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.CreateTable(name: "Users");
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.DropTable(name: "Users");
                }
            }
            """);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.NotNull(migration);
        Assert.Equal("NoAttribute", migration.MigrationName);
        Assert.NotNull(migration.UpBody);
        Assert.Contains("CreateTable", migration.UpBody);
        Assert.NotNull(migration.DownBody);
        Assert.Contains("DropTable", migration.DownBody);
    }

    [Fact]
    public void TryParse_BracesInRegularStringAndCharLiteral_ExtractsBothBodies()
    {
        string path = WriteMigration("""
            using Microsoft.EntityFrameworkCore.Migrations;

            namespace App.Migrations;

            public partial class CharLiteral : Migration
            {
                protected override void Up(MigrationBuilder migrationBuilder)
                {
                    char open = '{';
                    char close = '}';
                    migrationBuilder.Sql("SELECT '{' AS Marker");
                    migrationBuilder.CreateTable(name: "Users");
                }

                protected override void Down(MigrationBuilder migrationBuilder)
                {
                    migrationBuilder.DropTable(name: "Users");
                }
            }
            """);

        MigrationFile? migration = MigrationFile.TryParse(path);

        Assert.NotNull(migration);
        Assert.NotNull(migration.UpBody);
        Assert.Contains("CreateTable", migration.UpBody);
        Assert.DoesNotContain("DropTable", migration.UpBody);
        Assert.NotNull(migration.DownBody);
        Assert.Contains("DropTable", migration.DownBody);
        Assert.DoesNotContain("CreateTable", migration.DownBody);
    }

    private string WriteMigration(string content)
    {
        string path = Path.Combine(_directory, "20260101000000_Test.cs");
        File.WriteAllText(path, content);
        return path;
    }
}
