using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Growth.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExtendImportEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RefundOutcomes_LegalEntityId_ShopId_Channel_SourceRefundId",
                table: "RefundOutcomes");

            migrationBuilder.AddColumn<string>(
                name: "PayloadHash",
                table: "SpendObservations",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "IsCurrent",
                table: "SettlementAllocations",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsCurrent",
                table: "RefundOutcomes",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "Revision",
                table: "RefundOutcomes",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "PayloadHash",
                table: "OrderOutcomes",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PayloadHash",
                table: "IncomeObservations",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "InboundMessages",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ResponseJson",
                table: "InboundMessages",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "SettlementSnapshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    LegalEntityId = table.Column<string>(type: "TEXT", nullable: false),
                    ShopId = table.Column<string>(type: "TEXT", nullable: false),
                    Channel = table.Column<string>(type: "TEXT", nullable: false),
                    SettlementId = table.Column<string>(type: "TEXT", nullable: false),
                    SettlementVersion = table.Column<int>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    BankTxnIdsJson = table.Column<string>(type: "TEXT", nullable: false),
                    VarianceMinor = table.Column<long>(type: "INTEGER", nullable: false),
                    IsCurrent = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementSnapshots", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RefundOutcomes_LegalEntityId_ShopId_Channel_SourceRefundId_Revision",
                table: "RefundOutcomes",
                columns: new[] { "LegalEntityId", "ShopId", "Channel", "SourceRefundId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InboundMessages_LegalEntityId_ShopId_Channel_Source_IdempotencyKey",
                table: "InboundMessages",
                columns: new[] { "LegalEntityId", "ShopId", "Channel", "Source", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SettlementSnapshots_LegalEntityId_ShopId_Channel_SettlementId_SettlementVersion",
                table: "SettlementSnapshots",
                columns: new[] { "LegalEntityId", "ShopId", "Channel", "SettlementId", "SettlementVersion" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SettlementSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_RefundOutcomes_LegalEntityId_ShopId_Channel_SourceRefundId_Revision",
                table: "RefundOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_InboundMessages_LegalEntityId_ShopId_Channel_Source_IdempotencyKey",
                table: "InboundMessages");

            migrationBuilder.DropColumn(
                name: "PayloadHash",
                table: "SpendObservations");

            migrationBuilder.DropColumn(
                name: "IsCurrent",
                table: "SettlementAllocations");

            migrationBuilder.DropColumn(
                name: "IsCurrent",
                table: "RefundOutcomes");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "RefundOutcomes");

            migrationBuilder.DropColumn(
                name: "PayloadHash",
                table: "OrderOutcomes");

            migrationBuilder.DropColumn(
                name: "PayloadHash",
                table: "IncomeObservations");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "InboundMessages");

            migrationBuilder.DropColumn(
                name: "ResponseJson",
                table: "InboundMessages");

            migrationBuilder.CreateIndex(
                name: "IX_RefundOutcomes_LegalEntityId_ShopId_Channel_SourceRefundId",
                table: "RefundOutcomes",
                columns: new[] { "LegalEntityId", "ShopId", "Channel", "SourceRefundId" },
                unique: true);
        }
    }
}
