using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Migrations;
using RassAppControleFin.Domain.Entities.Finance;
using RassAppControleFin.Infrastructure.Persistence;
using RassAppControleFin.Infrastructure.Persistence.Migrations;
using Xunit;

namespace RassAppControleFin.IntegrationTests;

public sealed class ExpenseSchemaTests
{
    [Fact]
    public void Model_snapshot_and_unapplied_migration_agree_without_opening_a_connection()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=fin03_metadata_only;Username=unused").Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var model = db.GetService<IDesignTimeModel>().Model;
        var constraint = model.FindEntityType(typeof(Account))!.GetCheckConstraints()
            .Single(x => x.Name == "CK_Accounts_Balance").Sql;
        var migration = new ExpenseAccountingDeficit();
        Assert.Equal(constraint, migration.TargetModel.FindEntityType(typeof(Account).FullName!)!.GetCheckConstraints()
            .Single(x => x.Name == "CK_Accounts_Balance").Sql);
        var operations = migration.UpOperations;
        Assert.Equal(2, operations.Count);
        Assert.IsType<DropCheckConstraintOperation>(operations[0]);
        var addition = Assert.IsType<AddCheckConstraintOperation>(operations[1]);
        Assert.Equal("app", addition.Schema);
        Assert.Equal("Accounts", addition.Table);
        Assert.Equal(constraint, addition.Sql);
        Assert.Contains("'Bank','Wallet'", constraint);
        Assert.Contains("\"Balance\" >= -\"OverdraftLimit\"", constraint);
        Assert.Contains("-99999999999999.99", constraint);
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void Npgsql_generates_only_the_reviewed_21_to_22_change_without_opening_a_connection()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=fin03_metadata_only;Username=unused",
                postgres => postgres.MigrationsHistoryTable("__EFMigrationsHistory", "app")).Options);
        var script = db.GetService<IMigrator>().GenerateScript(
            "20261103112705_MonetizationFoundation", "20261127120000_ExpenseAccountingDeficit");
        Assert.Contains("ALTER TABLE app.\"Accounts\" DROP CONSTRAINT \"CK_Accounts_Balance\"", script);
        Assert.Contains("ADD CONSTRAINT \"CK_Accounts_Balance\" CHECK", script);
        Assert.Contains("'Bank','Wallet'", script);
        Assert.Contains("INSERT INTO app.\"__EFMigrationsHistory\"", script);
        Assert.Contains("20261127120000_ExpenseAccountingDeficit", script);
        Assert.DoesNotContain("UPDATE ", script);
        Assert.DoesNotContain("DELETE ", script);
        Assert.DoesNotContain("TRUNCATE ", script);
        Assert.DoesNotContain("GRANT ", script);
        Assert.DoesNotContain("REVOKE ", script);
        Assert.DoesNotContain("DISABLE ROW LEVEL SECURITY", script);
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }
    [Fact]
    public void Rollback_refuses_deficits_instead_of_modifying_existing_data()
    {
        var operations = new ExpenseAccountingDeficit().DownOperations;
        Assert.Equal(3, operations.Count);
        var guard = Assert.IsType<SqlOperation>(operations[0]);
        Assert.Contains("RAISE EXCEPTION", guard.Sql);
        Assert.DoesNotContain("DELETE", guard.Sql);
        Assert.DoesNotContain("UPDATE", guard.Sql);
        Assert.IsType<DropCheckConstraintOperation>(operations[1]);
        Assert.IsType<AddCheckConstraintOperation>(operations[2]);
    }
}
