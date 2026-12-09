using System;
using CareLoop.Platform.Data;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CareLoop.Readings.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "alerts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    threshold_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reading_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_value = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    tier = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    raised_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alerts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "enrolments",
                columns: table => new
                {
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    programme = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    enrolment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tier = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    last_event_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_enrolments", x => new { x.patient_id, x.programme });
                });

            migrationBuilder.CreateTable(
                name: "processed_events",
                columns: table => new
                {
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    consumer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_processed_events", x => new { x.event_id, x.consumer });
                });

            migrationBuilder.CreateTable(
                name: "readings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    systolic = table.Column<int>(type: "integer", nullable: true),
                    diastolic = table.Column<int>(type: "integer", nullable: true),
                    value = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    unit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recorded_offset_minutes = table.Column<int>(type: "integer", nullable: false),
                    source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_readings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "thresholds",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    programme = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    metric = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rule = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    lower = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    upper = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: true),
                    window_days = table.Column<int>(type: "integer", nullable: true),
                    consecutive_required = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_thresholds", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "alert_readings",
                columns: table => new
                {
                    alert_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reading_id = table.Column<Guid>(type: "uuid", nullable: false),
                    patient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    threshold_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_value = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_alert_readings", x => new { x.alert_id, x.reading_id });
                    table.ForeignKey(
                        name: "fk_alert_readings_alerts_alert_id",
                        column: x => x.alert_id,
                        principalTable: "alerts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_alert_readings_readings_reading_id",
                        column: x => x.reading_id,
                        principalTable: "readings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_alert_readings_thresholds_threshold_id",
                        column: x => x.threshold_id,
                        principalTable: "thresholds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "thresholds",
                columns: new[] { "id", "consecutive_required", "lower", "metric", "programme", "rule", "updated_at", "upper", "window_days" },
                values: new object[,]
                {
                    { new Guid("0193a000-0000-7000-8000-000000000001"), 1, null, "Systolic", "Hypertension", "OutsideRange", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 140m, null },
                    { new Guid("0193a000-0000-7000-8000-000000000002"), 1, null, "Diastolic", "Hypertension", "OutsideRange", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 90m, null },
                    { new Guid("0193a000-0000-7000-8000-000000000003"), 1, 4m, "Glucose", "Diabetes", "OutsideRange", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 11m, null },
                    { new Guid("0193a000-0000-7000-8000-000000000004"), 1, null, "Weight", "HeartFailure", "RiseWithinDays", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 2m, 3 },
                    { new Guid("0193a000-0000-7000-8000-000000000005"), 1, 50m, "HeartRate", "HeartFailure", "OutsideRange", new DateTimeOffset(new DateTime(2026, 12, 9, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 120m, null }
                });

            migrationBuilder.CreateIndex(
                name: "ix_alert_readings_reading_id",
                table: "alert_readings",
                column: "reading_id");

            migrationBuilder.CreateIndex(
                name: "ix_alert_readings_threshold_id",
                table: "alert_readings",
                column: "threshold_id");

            migrationBuilder.CreateIndex(
                name: "ix_alerts_one_open_per_patient_kind",
                table: "alerts",
                columns: new[] { "patient_id", "kind" },
                unique: true,
                filter: "status <> 'Closed'");

            migrationBuilder.CreateIndex(
                name: "ix_readings_patient_id_kind_recorded_at",
                table: "readings",
                columns: new[] { "patient_id", "kind", "recorded_at" });

            migrationBuilder.CreateIndex(
                name: "ix_thresholds_programme_metric",
                table: "thresholds",
                columns: new[] { "programme", "metric" },
                unique: true);

            foreach (var table in new[] { "readings", "alerts", "alert_readings", "enrolments" })
            {
                migrationBuilder.EnableRowLevelSecurity(table);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "alert_readings");

            migrationBuilder.DropTable(
                name: "enrolments");

            migrationBuilder.DropTable(
                name: "processed_events");

            migrationBuilder.DropTable(
                name: "alerts");

            migrationBuilder.DropTable(
                name: "readings");

            migrationBuilder.DropTable(
                name: "thresholds");
        }
    }
}
