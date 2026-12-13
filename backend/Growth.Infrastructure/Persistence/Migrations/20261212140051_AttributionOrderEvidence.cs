using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Growth.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AttributionOrderEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OrderId",
                table: "ConversionEvents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OrderOccurredAt",
                table: "ConversionEvents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceReference",
                table: "ConversionEvents",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OrderId",
                table: "ConversionEvents");

            migrationBuilder.DropColumn(
                name: "OrderOccurredAt",
                table: "ConversionEvents");

            migrationBuilder.DropColumn(
                name: "SourceReference",
                table: "ConversionEvents");
        }
    }
}
