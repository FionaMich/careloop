using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CareLoop.EpicIntegration.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class StandalonePatientChoice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "requested_epic_patient_id",
                table: "smart_sessions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "requested_epic_patient_id",
                table: "smart_sessions");
        }
    }
}
