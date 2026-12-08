using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace LateNot.Notifications.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PlanNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "plan_notices",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurrenceStart = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                    LeaveAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                    Signature = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Late = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                    Notices = table.Column<int>(type: "integer", nullable: false),
                    LastNoticeAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plan_notices", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_plan_notices_OwnerId_EventId_OccurrenceStart",
                schema: "notifications",
                table: "plan_notices",
                columns: new[] { "OwnerId", "EventId", "OccurrenceStart" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "plan_notices",
                schema: "notifications");
        }
    }
}
