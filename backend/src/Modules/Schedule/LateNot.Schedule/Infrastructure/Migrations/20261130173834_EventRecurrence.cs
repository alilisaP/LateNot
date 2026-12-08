using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LateNot.Schedule.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EventRecurrence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RecurrenceRule",
                schema: "schedule",
                table: "events",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RecurrenceRule",
                schema: "schedule",
                table: "events");
        }
    }
}
