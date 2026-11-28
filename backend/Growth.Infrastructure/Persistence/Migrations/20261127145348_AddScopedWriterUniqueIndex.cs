using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Growth.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddScopedWriterUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_SourceAuthorities_LegalEntityId_ShopId_Channel",
                table: "SourceAuthorities",
                columns: new[] { "LegalEntityId", "ShopId", "Channel" },
                unique: true,
                filter: "\"IsWriter\" = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SourceAuthorities_LegalEntityId_ShopId_Channel",
                table: "SourceAuthorities");
        }
    }
}
