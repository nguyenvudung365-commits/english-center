using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EnglishCenter.Modules.MediaNotification.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStudentFeedbackReply : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "RepliedAt",
                schema: "media_notification",
                table: "feedbacks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RepliedBy",
                schema: "media_notification",
                table: "feedbacks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reply",
                schema: "media_notification",
                table: "feedbacks",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RepliedAt",
                schema: "media_notification",
                table: "feedbacks");

            migrationBuilder.DropColumn(
                name: "RepliedBy",
                schema: "media_notification",
                table: "feedbacks");

            migrationBuilder.DropColumn(
                name: "Reply",
                schema: "media_notification",
                table: "feedbacks");
        }
    }
}
