using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace LateNot.Schedule.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CalendarSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<Instant>>(
                name: "ExcludedStarts",
                schema: "schedule",
                table: "events",
                type: "timestamp with time zone[]",
                nullable: false,
                defaultValueSql: "'{}'");   // existing events have no excluded occurrences

            migrationBuilder.AddColumn<string>(
                name: "ExternalId",
                schema: "schedule",
                table: "events",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceId",
                schema: "schedule",
                table: "events",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "calendar_sources",
                schema: "schedule",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    TimeZoneId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LastSyncedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UnresolvedLocations = table.Column<List<string>>(type: "text[]", nullable: false),
                    PendingLocations = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_calendar_sources", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_events_OwnerId_SourceId_ExternalId",
                schema: "schedule",
                table: "events",
                columns: new[] { "OwnerId", "SourceId", "ExternalId" },
                unique: true,
                filter: "\"SourceId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_calendar_sources_OwnerId",
                schema: "schedule",
                table: "calendar_sources",
                column: "OwnerId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "calendar_sources",
                schema: "schedule");

            migrationBuilder.DropIndex(
                name: "IX_events_OwnerId_SourceId_ExternalId",
                schema: "schedule",
                table: "events");

            migrationBuilder.DropColumn(
                name: "ExcludedStarts",
                schema: "schedule",
                table: "events");

            migrationBuilder.DropColumn(
                name: "ExternalId",
                schema: "schedule",
                table: "events");

            migrationBuilder.DropColumn(
                name: "SourceId",
                schema: "schedule",
                table: "events");
        }
    }
}
