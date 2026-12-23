using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WebMaker.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddWebsiteVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Excluded",
                table: "ImportJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ExcludedReason",
                table: "Businesses",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ManualInclude",
                table: "Businesses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "WebsiteMatchScore",
                table: "Businesses",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ApiUsages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Provider = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Period = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Count = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApiUsages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "WebsiteCheckRuns",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BusinessId = table.Column<int>(type: "int", nullable: false),
                    CheckedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Url = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    MatchScore = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    WebSearch = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    DurationMs = table.Column<int>(type: "int", nullable: false),
                    EvidenceJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebsiteCheckRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebsiteCheckRuns_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ApiUsages_Provider_Period",
                table: "ApiUsages",
                columns: new[] { "Provider", "Period" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebsiteCheckRuns_BusinessId_CheckedAt",
                table: "WebsiteCheckRuns",
                columns: new[] { "BusinessId", "CheckedAt" });

            // Nye statusnavne. Negative resultater fra den gamle metode (uden DNS-over-HTTPS og websøgning) er ikke
            // verificerede og sættes til "Ikke tjekket", så de tjekkes igen med den nye metode.
            migrationBuilder.Sql("UPDATE Businesses SET WebsiteStatus = 'WebsiteFound' WHERE WebsiteStatus = 'HasWebsite'");
            migrationBuilder.Sql("UPDATE Businesses SET WebsiteStatus = 'Uncertain' WHERE WebsiteStatus = 'PossibleWebsite'");
            migrationBuilder.Sql("UPDATE Businesses SET WebsiteStatus = 'NotChecked', WebsiteCheckNote = N'Tjekket med den gamle metode – tjek igen' WHERE WebsiteStatus IN ('None', 'SocialOnly')");
            migrationBuilder.Sql("UPDATE Businesses SET WebsiteStatus = 'NotChecked' WHERE WebsiteStatus = 'Unknown'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Businesses SET WebsiteStatus = 'HasWebsite' WHERE WebsiteStatus = 'WebsiteFound'");
            migrationBuilder.Sql("UPDATE Businesses SET WebsiteStatus = 'PossibleWebsite' WHERE WebsiteStatus = 'Uncertain'");
            migrationBuilder.Sql("UPDATE Businesses SET WebsiteStatus = 'None' WHERE WebsiteStatus = 'NoWebsiteFound'");
            migrationBuilder.Sql("UPDATE Businesses SET WebsiteStatus = 'Unknown' WHERE WebsiteStatus IN ('NotChecked', 'CheckFailed')");

            migrationBuilder.DropTable(
                name: "ApiUsages");

            migrationBuilder.DropTable(
                name: "WebsiteCheckRuns");

            migrationBuilder.DropColumn(
                name: "Excluded",
                table: "ImportJobs");

            migrationBuilder.DropColumn(
                name: "ExcludedReason",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "ManualInclude",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "WebsiteMatchScore",
                table: "Businesses");
        }
    }
}
