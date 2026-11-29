using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RassAppControleFin.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreditCardInvoiceCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ChargesAmount",
                schema: "app",
                table: "CreditCardInvoices",
                type: "numeric(16,2)",
                precision: 16,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ChargesPaidAmount",
                schema: "app",
                table: "CreditCardInvoices",
                type: "numeric(16,2)",
                precision: 16,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "CreditCardAdjustments",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CardId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceInvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    PurchaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    OriginalAdjustmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SnapshotJson = table.Column<string>(type: "jsonb", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditCardAdjustments", x => new { x.TenantId, x.UserId, x.Id });
                    table.CheckConstraint("CK_CreditCardAdjustments_Currency", "\"Currency\" IN ('BRL','USD','EUR')");
                    table.CheckConstraint("CK_CreditCardAdjustments_Kind", "\"Kind\" IN ('Interest','Fee','PurchaseEdit','PurchaseCancel','ChargeCorrection')");
                    table.CheckConstraint("CK_CreditCardAdjustments_Scope", "length(btrim(\"UserId\")) BETWEEN 1 AND 256 AND \"Version\" > 0 AND length(btrim(\"Reason\")) > 0");
                    table.ForeignKey(
                        name: "FK_CreditCardAdjustments_CreditCardAdjustments_TenantId_UserId~",
                        columns: x => new { x.TenantId, x.UserId, x.OriginalAdjustmentId },
                        principalSchema: "app",
                        principalTable: "CreditCardAdjustments",
                        principalColumns: new[] { "TenantId", "UserId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CreditCardAdjustments_CreditCardInvoices_TenantId_UserId_In~",
                        columns: x => new { x.TenantId, x.UserId, x.InvoiceId },
                        principalSchema: "app",
                        principalTable: "CreditCardInvoices",
                        principalColumns: new[] { "TenantId", "UserId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CreditCardAdjustments_CreditCardInvoices_TenantId_UserId_So~",
                        columns: x => new { x.TenantId, x.UserId, x.SourceInvoiceId },
                        principalSchema: "app",
                        principalTable: "CreditCardInvoices",
                        principalColumns: new[] { "TenantId", "UserId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CreditCardAdjustments_CreditCardPurchases_TenantId_UserId_P~",
                        columns: x => new { x.TenantId, x.UserId, x.PurchaseId },
                        principalSchema: "app",
                        principalTable: "CreditCardPurchases",
                        principalColumns: new[] { "TenantId", "UserId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CreditCardAdjustments_CreditCards_TenantId_UserId_CardId",
                        columns: x => new { x.TenantId, x.UserId, x.CardId },
                        principalSchema: "app",
                        principalTable: "CreditCards",
                        principalColumns: new[] { "TenantId", "UserId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CreditCardAdjustments_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "app",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CreditCardInvoices_Charges",
                schema: "app",
                table: "CreditCardInvoices",
                sql: "\"ChargesAmount\" BETWEEN 0 AND \"TotalAmount\" AND \"ChargesPaidAmount\" BETWEEN 0 AND \"ChargesAmount\" AND \"ChargesPaidAmount\" <= \"PaidAmount\" AND \"PaidAmount\" - \"ChargesPaidAmount\" <= \"TotalAmount\" - \"ChargesAmount\"");

            migrationBuilder.CreateIndex(
                name: "IX_CreditCardAdjustments_TenantId_UserId_CardId_CreatedAt_Id",
                schema: "app",
                table: "CreditCardAdjustments",
                columns: new[] { "TenantId", "UserId", "CardId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CreditCardAdjustments_TenantId_UserId_InvoiceId",
                schema: "app",
                table: "CreditCardAdjustments",
                columns: new[] { "TenantId", "UserId", "InvoiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_CreditCardAdjustments_TenantId_UserId_OriginalAdjustmentId",
                schema: "app",
                table: "CreditCardAdjustments",
                columns: new[] { "TenantId", "UserId", "OriginalAdjustmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_CreditCardAdjustments_TenantId_UserId_PurchaseId",
                schema: "app",
                table: "CreditCardAdjustments",
                columns: new[] { "TenantId", "UserId", "PurchaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_CreditCardAdjustments_TenantId_UserId_SourceInvoiceId",
                schema: "app",
                table: "CreditCardAdjustments",
                columns: new[] { "TenantId", "UserId", "SourceInvoiceId" });
            migrationBuilder.Sql("""
                ALTER TABLE app."CreditCardAdjustments" ENABLE ROW LEVEL SECURITY;
                ALTER TABLE app."CreditCardAdjustments" FORCE ROW LEVEL SECURITY;
                REVOKE ALL ON app."CreditCardAdjustments" FROM PUBLIC, rass_app_runtime_v2;
                GRANT SELECT, INSERT ON app."CreditCardAdjustments" TO rass_app_runtime_v2;
                CREATE POLICY finance_adjustments_read ON app."CreditCardAdjustments" FOR SELECT USING (
                    "TenantId"=NULLIF(current_setting('app.tenant_id',true),'')::uuid
                    AND "UserId"=NULLIF(current_setting('app.user_id',true),'')
                );
                CREATE POLICY finance_adjustments_insert ON app."CreditCardAdjustments" FOR INSERT WITH CHECK (
                    "TenantId"=NULLIF(current_setting('app.tenant_id',true),'')::uuid
                    AND "UserId"=NULLIF(current_setting('app.user_id',true),'')
                );
                """);        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Migrator-owned tables only; changes are transactional. A failure restores FORCE RLS.
            migrationBuilder.Sql("""
                ALTER TABLE app."CreditCardAdjustments" NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE app."CreditCardInvoices" NO FORCE ROW LEVEL SECURITY;
                DO $guard$ BEGIN
                  IF EXISTS(SELECT 1 FROM app."CreditCardAdjustments") OR EXISTS(
                    SELECT 1 FROM app."CreditCardInvoices" WHERE "ChargesAmount"<>0 OR "ChargesPaidAmount"<>0)
                  THEN RAISE EXCEPTION 'Rollback blocked: preserve card adjustments and charge allocations; use a reviewed forward fix.';
                  END IF;
                END $guard$;
                ALTER TABLE app."CreditCardAdjustments" FORCE ROW LEVEL SECURITY;
                ALTER TABLE app."CreditCardInvoices" FORCE ROW LEVEL SECURITY;
                """);
            migrationBuilder.DropTable(
                name: "CreditCardAdjustments",
                schema: "app");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CreditCardInvoices_Charges",
                schema: "app",
                table: "CreditCardInvoices");

            migrationBuilder.DropColumn(
                name: "ChargesAmount",
                schema: "app",
                table: "CreditCardInvoices");

            migrationBuilder.DropColumn(
                name: "ChargesPaidAmount",
                schema: "app",
                table: "CreditCardInvoices");
        }
    }
}
