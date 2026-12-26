using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Index.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SpendingHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MapsFrom",
                table: "BudgetCategories",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SpendingDays",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Date = table.Column<string>(type: "TEXT", nullable: false),
                    CategoryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Amount = table.Column<decimal>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpendingDays", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SpendingReadStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    LastReadUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    PlacementFingerprint = table.Column<string>(type: "TEXT", nullable: false),
                    FirstMonthByBankJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpendingReadStates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SpendingDays_Date",
                table: "SpendingDays",
                column: "Date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SpendingDays");

            migrationBuilder.DropTable(
                name: "SpendingReadStates");

            migrationBuilder.DropColumn(
                name: "MapsFrom",
                table: "BudgetCategories");
        }
    }
}
