using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Growth.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GrowthPlanningWorkflows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OfferScenarios",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ScenarioId = table.Column<string>(type: "TEXT", nullable: false),
                    LegalEntityId = table.Column<string>(type: "TEXT", nullable: false),
                    ShopId = table.Column<string>(type: "TEXT", nullable: false),
                    Channel = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    RevenueMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    AdsMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    BookingMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    VoucherMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    CommissionMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    CogsMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    ShippingMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    FeesMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    ContributionMinor = table.Column<long>(type: "INTEGER", nullable: true),
                    Currency = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OfferScenarios", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OptimizationProposals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ProposalId = table.Column<string>(type: "TEXT", nullable: false),
                    LegalEntityId = table.Column<string>(type: "TEXT", nullable: false),
                    ShopId = table.Column<string>(type: "TEXT", nullable: false),
                    Channel = table.Column<string>(type: "TEXT", nullable: false),
                    Reason = table.Column<string>(type: "TEXT", nullable: false),
                    EvidenceJson = table.Column<string>(type: "TEXT", nullable: false),
                    RuleVersion = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    SampleStatus = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedBy = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ReviewedByUserId = table.Column<string>(type: "TEXT", nullable: true),
                    ReviewedBy = table.Column<string>(type: "TEXT", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
                    RejectionReason = table.Column<string>(type: "TEXT", nullable: true),
                    Version = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OptimizationProposals", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OfferScenarios_LegalEntityId_ShopId_Channel_CreatedAt",
                table: "OfferScenarios",
                columns: new[] { "LegalEntityId", "ShopId", "Channel", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OfferScenarios_LegalEntityId_ShopId_Channel_ScenarioId",
                table: "OfferScenarios",
                columns: new[] { "LegalEntityId", "ShopId", "Channel", "ScenarioId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OptimizationProposals_LegalEntityId_ShopId_Channel_CreatedAt",
                table: "OptimizationProposals",
                columns: new[] { "LegalEntityId", "ShopId", "Channel", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OptimizationProposals_LegalEntityId_ShopId_Channel_ProposalId",
                table: "OptimizationProposals",
                columns: new[] { "LegalEntityId", "ShopId", "Channel", "ProposalId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OfferScenarios");

            migrationBuilder.DropTable(
                name: "OptimizationProposals");
        }
    }
}
