using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kaon.Migrations
{
    /// <inheritdoc />
    public partial class PilotMetrics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "FeeReasonable",
                table: "OrderFeedbacks",
                newName: "FeeRating");

            // Old answers were Yes (1) or No (0). Yes becomes 4 and No becomes 2 on the new 1-to-5 scale.
            migrationBuilder.Sql("UPDATE OrderFeedbacks SET FeeRating = CASE FeeRating WHEN 1 THEN 4 WHEN 0 THEN 2 ELSE NULL END WHERE FeeRating IS NOT NULL;");

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Users",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Users");

            migrationBuilder.Sql("UPDATE OrderFeedbacks SET FeeRating = CASE WHEN FeeRating >= 4 THEN 1 ELSE 0 END WHERE FeeRating IS NOT NULL;");

            migrationBuilder.RenameColumn(
                name: "FeeRating",
                table: "OrderFeedbacks",
                newName: "FeeReasonable");
        }
    }
}
