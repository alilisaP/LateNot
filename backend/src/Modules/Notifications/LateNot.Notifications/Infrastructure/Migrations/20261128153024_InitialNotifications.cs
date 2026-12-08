using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace LateNot.Notifications.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "notifications");

            migrationBuilder.CreateTable(
                name: "notification_log",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Stage = table.Column<int>(type: "integer", nullable: false),
                    DueAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                    SentAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                    Channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Message = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_log", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "telegram_links",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChatId = table.Column<long>(type: "bigint", nullable: true),
                    PendingCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    PendingCodeExpiresAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true),
                    LinkedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_telegram_links", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_notification_log_OwnerId_EventId_Stage",
                schema: "notifications",
                table: "notification_log",
                columns: new[] { "OwnerId", "EventId", "Stage" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_telegram_links_ChatId",
                schema: "notifications",
                table: "telegram_links",
                column: "ChatId");

            migrationBuilder.CreateIndex(
                name: "IX_telegram_links_OwnerId",
                schema: "notifications",
                table: "telegram_links",
                column: "OwnerId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "notification_log",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "telegram_links",
                schema: "notifications");
        }
    }
}
