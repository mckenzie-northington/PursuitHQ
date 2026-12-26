using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PursuitHQ.API.Migrations
{
    /// <inheritdoc />
    public partial class AddAssignmentTypeAndDueTime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // true, not the generated false: every assignment that exists was
            // entered with a time, and false would hide that time on the
            // calendar, dashboard and reminder emails. The model sets it on
            // every insert, so this default only ever fills existing rows.
            migrationBuilder.AddColumn<bool>(
                name: "HasDueTime",
                table: "Assignments",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "Type",
                table: "Assignments",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HasDueTime",
                table: "Assignments");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "Assignments");
        }
    }
}
