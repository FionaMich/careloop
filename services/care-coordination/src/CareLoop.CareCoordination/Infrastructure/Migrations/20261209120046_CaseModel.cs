using System;
using CareLoop.Platform.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CareLoop.CareCoordination.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CaseModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cases",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    assigned_to = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    outcome_code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cases", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "patient_contexts",
                columns: table => new
                {
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    programme = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    tier = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    enrolled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_patient_contexts", x => x.patient_id);
                });

            migrationBuilder.CreateTable(
                name: "case_reasons",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    alert_kind = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    alert_closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_case_reasons", x => x.id);
                    table.ForeignKey(
                        name: "fk_case_reasons_cases_case_id",
                        column: x => x.case_id,
                        principalTable: "cases",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_case_reasons_case_id",
                table: "case_reasons",
                column: "case_id");

            migrationBuilder.CreateIndex(
                name: "ix_case_reasons_source_id",
                table: "case_reasons",
                column: "source_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cases_patient_id",
                table: "cases",
                column: "patient_id",
                unique: true,
                filter: "state <> 'Closed'");

            migrationBuilder.CreateIndex(
                name: "ix_cases_state_priority_opened_at",
                table: "cases",
                columns: new[] { "state", "priority", "opened_at" });

            migrationBuilder.CreateIndex(
                name: "ix_patient_contexts_programme_tier",
                table: "patient_contexts",
                columns: new[] { "programme", "tier" });

            // Staff and service sessions see every row; a patient-scoped session sees only its own patient.
            migrationBuilder.EnableRowLevelSecurity("cases");
            migrationBuilder.EnableRowLevelSecurity("case_reasons");
            migrationBuilder.EnableRowLevelSecurity("patient_contexts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "case_reasons");

            migrationBuilder.DropTable(
                name: "patient_contexts");

            migrationBuilder.DropTable(
                name: "cases");
        }
    }
}
