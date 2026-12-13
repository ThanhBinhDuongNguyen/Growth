using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Growth.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AttributionRevocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AttributionAssignments_LegalEntityId_ShopId_Channel_OrderId_Model_CampaignId",
                table: "AttributionAssignments");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RevokedAt",
                table: "AttributionAssignments",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttributionAssignments_LegalEntityId_ShopId_Channel_OrderId_Model_CampaignId",
                table: "AttributionAssignments",
                columns: new[] { "LegalEntityId", "ShopId", "Channel", "OrderId", "Model", "CampaignId" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AttributionAssignments_LegalEntityId_ShopId_Channel_OrderId_Model_CampaignId",
                table: "AttributionAssignments");

            migrationBuilder.DropColumn(
                name: "RevokedAt",
                table: "AttributionAssignments");

            migrationBuilder.CreateIndex(
                name: "IX_AttributionAssignments_LegalEntityId_ShopId_Channel_OrderId_Model_CampaignId",
                table: "AttributionAssignments",
                columns: new[] { "LegalEntityId", "ShopId", "Channel", "OrderId", "Model", "CampaignId" },
                unique: true);
        }
    }
}
