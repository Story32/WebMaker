using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebMaker.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddGeocoding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GeocodeNote",
                table: "Businesses",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "GeocodedAt",
                table: "Businesses",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GeocodeNote",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "GeocodedAt",
                table: "Businesses");
        }
    }
}
