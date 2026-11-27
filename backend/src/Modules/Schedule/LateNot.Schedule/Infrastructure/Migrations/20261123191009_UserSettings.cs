using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LateNot.Schedule.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UserSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "user_settings",
                schema: "schedule",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefaultOriginPlaceId = table.Column<Guid>(type: "uuid", nullable: true),
                    BufferMinutes = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_settings", x => x.Id);
                    table.CheckConstraint("ck_user_settings_buffer", "\"BufferMinutes\" BETWEEN 0 AND 120");
                    table.ForeignKey(
                        name: "FK_user_settings_places_DefaultOriginPlaceId",
                        column: x => x.DefaultOriginPlaceId,
                        principalSchema: "schedule",
                        principalTable: "places",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_user_settings_DefaultOriginPlaceId",
                schema: "schedule",
                table: "user_settings",
                column: "DefaultOriginPlaceId");

            migrationBuilder.CreateIndex(
                name: "IX_user_settings_OwnerId",
                schema: "schedule",
                table: "user_settings",
                column: "OwnerId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_settings",
                schema: "schedule");
        }
    }
}
