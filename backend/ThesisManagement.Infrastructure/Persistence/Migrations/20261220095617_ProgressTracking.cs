using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ThesisManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ProgressTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Summary",
                table: "Submissions",
                type: "longtext",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MissingSubmission",
                table: "ProgressComments",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ReminderKey",
                table: "Notifications",
                type: "varchar(180)",
                maxLength: 180,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Attachment_ContentType",
                table: "Messages",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Attachment_FileName",
                table: "Messages",
                type: "varchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Attachment_SizeBytes",
                table: "Messages",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Attachment_StorageKey",
                table: "Messages",
                type: "varchar(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PrivateFileParts",
                columns: table => new
                {
                    FileId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Data = table.Column<byte[]>(type: "longblob", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrivateFileParts", x => new { x.FileId, x.Position });
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_ReminderKey",
                table: "Notifications",
                column: "ReminderKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PrivateFileParts");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_ReminderKey",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "Summary",
                table: "Submissions");

            migrationBuilder.DropColumn(
                name: "MissingSubmission",
                table: "ProgressComments");

            migrationBuilder.DropColumn(
                name: "ReminderKey",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "Attachment_ContentType",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "Attachment_FileName",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "Attachment_SizeBytes",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "Attachment_StorageKey",
                table: "Messages");
        }
    }
}
