using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Folio.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Outlines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Outlines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Title = table.Column<string>(type: "TEXT", nullable: false),
                    GoogleDocId = table.Column<string>(type: "TEXT", nullable: false),
                    GoogleDocName = table.Column<string>(type: "TEXT", nullable: false),
                    Text = table.Column<string>(type: "TEXT", nullable: false),
                    WordCount = table.Column<int>(type: "INTEGER", nullable: false),
                    SeriesId = table.Column<Guid>(type: "TEXT", nullable: true),
                    BookProjectId = table.Column<Guid>(type: "TEXT", nullable: true),
                    BookNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    HomeLabel = table.Column<string>(type: "TEXT", nullable: false),
                    Number = table.Column<int>(type: "INTEGER", nullable: false),
                    PreviousOutlineId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Stage = table.Column<int>(type: "INTEGER", nullable: false),
                    ReadingJson = table.Column<string>(type: "TEXT", nullable: true),
                    PdfPath = table.Column<string>(type: "TEXT", nullable: true),
                    Attempts = table.Column<int>(type: "INTEGER", nullable: false),
                    LastError = table.Column<string>(type: "TEXT", nullable: true),
                    RetryNotBeforeUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    OnRemarkable = table.Column<bool>(type: "INTEGER", nullable: false),
                    RemarkableSettled = table.Column<bool>(type: "INTEGER", nullable: false),
                    DriveFileId = table.Column<string>(type: "TEXT", nullable: true),
                    DriveSettled = table.Column<bool>(type: "INTEGER", nullable: false),
                    DeliveryNote = table.Column<string>(type: "TEXT", nullable: true),
                    SpendJson = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ReadAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    PutAwayAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    DeletedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Outlines", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OutlineExchanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    OutlineId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PersonaId = table.Column<string>(type: "TEXT", nullable: false),
                    Question = table.Column<string>(type: "TEXT", nullable: false),
                    AnswerJson = table.Column<string>(type: "TEXT", nullable: false),
                    AskedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutlineExchanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OutlineExchanges_Outlines_OutlineId",
                        column: x => x.OutlineId,
                        principalTable: "Outlines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OutlineExchanges_OutlineId_PersonaId_AskedAtUtc",
                table: "OutlineExchanges",
                columns: new[] { "OutlineId", "PersonaId", "AskedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Outlines_Stage",
                table: "Outlines",
                column: "Stage");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OutlineExchanges");

            migrationBuilder.DropTable(
                name: "Outlines");
        }
    }
}
