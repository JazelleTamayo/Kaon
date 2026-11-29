using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kaon.Migrations
{
    /// <inheritdoc />
    public partial class LandingReferrals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReferralCode",
                table: "StoreSettings",
                type: "TEXT",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReferralRewardedAt",
                table: "StoreSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReferredAt",
                table: "StoreSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReferredByStoreId",
                table: "StoreSettings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FacebookUrl",
                table: "PlatformSettings",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InstagramUrl",
                table: "PlatformSettings",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReferralRewardDays",
                table: "PlatformSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.AddColumn<string>(
                name: "TikTokUrl",
                table: "PlatformSettings",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Inquiries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Contact = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Carinderia = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    Message = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    DoneAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Inquiries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PageVisits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Page = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    At = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PageVisits", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StoreSettings_ReferralCode",
                table: "StoreSettings",
                column: "ReferralCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StoreSettings_ReferredByStoreId",
                table: "StoreSettings",
                column: "ReferredByStoreId");

            migrationBuilder.CreateIndex(
                name: "IX_Inquiries_CreatedAt",
                table: "Inquiries",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_PageVisits_Page_At",
                table: "PageVisits",
                columns: new[] { "Page", "At" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Inquiries");

            migrationBuilder.DropTable(
                name: "PageVisits");

            migrationBuilder.DropIndex(
                name: "IX_StoreSettings_ReferralCode",
                table: "StoreSettings");

            migrationBuilder.DropIndex(
                name: "IX_StoreSettings_ReferredByStoreId",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "ReferralCode",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "ReferralRewardedAt",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "ReferredAt",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "ReferredByStoreId",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "FacebookUrl",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "InstagramUrl",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "ReferralRewardDays",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "TikTokUrl",
                table: "PlatformSettings");
        }
    }
}
