// Conflict rule: readings are append-only. A reading is never edited, so two devices can only add rows; merging is a union by id.
import type { LocalReading } from '../domain/types';
import type { Sql } from './sql';

export const READINGS_DDL = `CREATE TABLE IF NOT EXISTS readings (
  id TEXT PRIMARY KEY, patient_id TEXT NOT NULL, kind TEXT NOT NULL, systolic INTEGER, diastolic INTEGER, value REAL,
  unit TEXT NOT NULL, recorded_at TEXT NOT NULL, source TEXT NOT NULL, synced_at TEXT)`;

export interface ReadingsTable {
  list(patientId: string): Promise<LocalReading[]>;
  upsertMany(readings: LocalReading[]): Promise<void>;
}

interface Row {
  id: string; patient_id: string; kind: LocalReading['kind']; systolic: number | null; diastolic: number | null; value: number | null;
  unit: string; recorded_at: string; source: LocalReading['source']; synced_at: string | null;
}

export function sqliteReadings(sql: Sql): ReadingsTable {
  return {
    async list(patientId) {
      const rows = await sql.all<Row>('SELECT * FROM readings WHERE patient_id = ? ORDER BY recorded_at DESC', [patientId]);
      return rows.map((r) => ({
        id: r.id, patientId: r.patient_id, kind: r.kind, systolic: r.systolic ?? undefined, diastolic: r.diastolic ?? undefined,
        value: r.value ?? undefined, unit: r.unit, recordedAt: r.recorded_at, source: r.source, syncedAt: r.synced_at,
      }));
    },
    async upsertMany(readings) {
      for (const r of readings) {
        await sql.run(
          'INSERT OR REPLACE INTO readings VALUES (?,?,?,?,?,?,?,?,?,?)',
          [r.id, r.patientId, r.kind, r.systolic ?? null, r.diastolic ?? null, r.value ?? null, r.unit, r.recordedAt, r.source, r.syncedAt],
        );
      }
    },
  };
}
