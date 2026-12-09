using Microsoft.EntityFrameworkCore.Migrations;

namespace CareLoop.Platform.Data;

public static class RowLevelSecurity
{
    public const string PatientSetting = "app.patient_id";

    /// <summary>
    /// Restricts a table to one patient's rows whenever the session sets <c>app.patient_id</c>.
    /// Staff and service sessions leave it unset and see every row; a patient-scoped request sets it with
    /// <c>set_config('app.patient_id', id, true)</c> (transaction-local, so a pooled connection never carries
    /// it to the next request). FORCE applies the policy to the table owner too.
    /// </summary>
    public static void EnableRowLevelSecurity(this MigrationBuilder migration, string table, string column = "patient_id")
    {
        // NULLIF, not a cast guarded by OR: Postgres may evaluate both sides, and after a transaction-local
        // set_config the session value is '' rather than NULL, which would fail a plain ::uuid cast.
        var setting = $"NULLIF(current_setting('{PatientSetting}', true), '')";
        var predicate = $"{setting} IS NULL OR {column} = {setting}::uuid";
        migration.Sql($"""
            ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;
            ALTER TABLE {table} FORCE ROW LEVEL SECURITY;
            CREATE POLICY {table}_patient_isolation ON {table} USING ({predicate}) WITH CHECK ({predicate});
            """);
    }
}
