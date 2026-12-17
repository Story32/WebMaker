using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebMaker.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddRegion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Region",
                table: "Businesses",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_City",
                table: "Businesses",
                column: "City");

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_Region",
                table: "Businesses",
                column: "Region");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Businesses_City",
                table: "Businesses");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_Region",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "Region",
                table: "Businesses");
        }
    }
}
