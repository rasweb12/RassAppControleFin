using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RassAppControleFin.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261127120000_ExpenseAccountingDeficit")]
public sealed partial class ExpenseAccountingDeficit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("CK_Accounts_Balance", "Accounts", "app");
        migrationBuilder.AddCheckConstraint("CK_Accounts_Balance", "Accounts",
            "\"OverdraftLimit\" >= 0 AND \"Balance\" BETWEEN -99999999999999.99 AND 99999999999999.99 AND (\"Type\" IN ('Bank','Wallet') OR \"Balance\" >= -\"OverdraftLimit\")", "app");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never erase, normalize or silently raise limits to make rollback possible.
        migrationBuilder.Sql("""
            DO $$ BEGIN
              IF EXISTS (SELECT 1 FROM app."Accounts" WHERE "Balance" < -"OverdraftLimit") THEN
                RAISE EXCEPTION 'Accounting deficits require an approved reconciliation before rollback';
              END IF;
            END $$;
            """);
        migrationBuilder.DropCheckConstraint("CK_Accounts_Balance", "Accounts", "app");
        migrationBuilder.AddCheckConstraint("CK_Accounts_Balance", "Accounts",
            "\"OverdraftLimit\" >= 0 AND \"Balance\" >= -\"OverdraftLimit\"", "app");
    }
}
