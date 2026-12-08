using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace LateNot.Notifications.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OccurrenceReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_notification_log_OwnerId_EventId_Stage",
                schema: "notifications",
                table: "notification_log");

            migrationBuilder.AddColumn<Instant>(
                name: "OccurrenceStart",
                schema: "notifications",
                table: "notification_log",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: NodaTime.Instant.FromUnixTimeTicks(0L));

            migrationBuilder.CreateIndex(
                name: "IX_notification_log_OwnerId_EventId_OccurrenceStart_Stage",
                schema: "notifications",
                table: "notification_log",
                columns: new[] { "OwnerId", "EventId", "OccurrenceStart", "Stage" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_notification_log_OwnerId_EventId_OccurrenceStart_Stage",
                schema: "notifications",
                table: "notification_log");

            migrationBuilder.DropColumn(
                name: "OccurrenceStart",
                schema: "notifications",
                table: "notification_log");

            migrationBuilder.CreateIndex(
                name: "IX_notification_log_OwnerId_EventId_Stage",
                schema: "notifications",
                table: "notification_log",
                columns: new[] { "OwnerId", "EventId", "Stage" },
                unique: true);
        }
    }
}
