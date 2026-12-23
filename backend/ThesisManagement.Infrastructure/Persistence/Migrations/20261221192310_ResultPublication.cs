using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ThesisManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ResultPublication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "WeightDefense",
                table: "Results",
                type: "decimal(4,3)",
                precision: 4,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "WeightReviewer",
                table: "Results",
                type: "decimal(4,3)",
                precision: 4,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "WeightSupervisor",
                table: "Results",
                type: "decimal(4,3)",
                precision: 4,
                scale: 3,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ResultJournal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ThesisId = table.Column<Guid>(type: "char(36)", nullable: false),
                    AdminId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Action = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    PreviousTotal = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: true),
                    Total = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    At = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ResultJournal", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ResultJournal_Theses_ThesisId",
                        column: x => x.ThesisId,
                        principalTable: "Theses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ResultJournal_Users_AdminId",
                        column: x => x.AdminId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ScoreCorrections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ResultId = table.Column<Guid>(type: "char(36)", nullable: false),
                    AdminId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Type = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    ExaminerId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PreviousValue = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    NewValue = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    Reason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScoreCorrections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ScoreCorrections_Results_ResultId",
                        column: x => x.ResultId,
                        principalTable: "Results",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ScoreCorrections_Users_AdminId",
                        column: x => x.AdminId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ResultJournal_AdminId",
                table: "ResultJournal",
                column: "AdminId");

            migrationBuilder.CreateIndex(
                name: "IX_ResultJournal_ThesisId_At",
                table: "ResultJournal",
                columns: new[] { "ThesisId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_ScoreCorrections_AdminId",
                table: "ScoreCorrections",
                column: "AdminId");

            migrationBuilder.CreateIndex(
                name: "IX_ScoreCorrections_ResultId",
                table: "ScoreCorrections",
                column: "ResultId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ResultJournal");

            migrationBuilder.DropTable(
                name: "ScoreCorrections");

            migrationBuilder.DropColumn(
                name: "WeightDefense",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "WeightReviewer",
                table: "Results");

            migrationBuilder.DropColumn(
                name: "WeightSupervisor",
                table: "Results");
        }
    }
}
