using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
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
