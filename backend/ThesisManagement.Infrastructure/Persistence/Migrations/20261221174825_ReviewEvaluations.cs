using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ThesisManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReviewEvaluations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReviewEvaluationJournal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ThesisId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ReviewerId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Action = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    At = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReviewEvaluationJournal", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReviewEvaluationJournal_Theses_ThesisId",
                        column: x => x.ThesisId,
                        principalTable: "Theses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReviewEvaluationJournal_Users_ReviewerId",
                        column: x => x.ReviewerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ReviewEvaluations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Strengths = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: true),
                    Weaknesses = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: true),
                    Questions = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ReviewAssignmentId = table.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReviewEvaluations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReviewEvaluations_ReviewAssignments_ReviewAssignmentId",
                        column: x => x.ReviewAssignmentId,
                        principalTable: "ReviewAssignments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ReviewEvaluationJournal_ReviewerId",
                table: "ReviewEvaluationJournal",
                column: "ReviewerId");

            migrationBuilder.CreateIndex(
                name: "IX_ReviewEvaluationJournal_ThesisId_At",
                table: "ReviewEvaluationJournal",
                columns: new[] { "ThesisId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_ReviewEvaluations_ReviewAssignmentId",
                table: "ReviewEvaluations",
                column: "ReviewAssignmentId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReviewEvaluationJournal");

            migrationBuilder.DropTable(
                name: "ReviewEvaluations");
        }
    }
}
