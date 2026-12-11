// Conflict rule: medicine events are last-writer-wins by device timestamp (the `at` column), per dose (medicine and slot).
// shortcut: no server route takes these yet, so they stay on the device; enqueue them in the outbox when care-record gains one (section 09).
import type { MedicineEvent } from '../domain/types';
import type { Sql } from './sql';

export const MEDICINE_EVENTS_DDL = `CREATE TABLE IF NOT EXISTS medicine_events (
  id TEXT PRIMARY KEY, patient_id TEXT NOT NULL, medicine_id TEXT NOT NULL, kind TEXT NOT NULL, at TEXT NOT NULL, slot TEXT)`;

/** Phones that created the table before dose slots existed get the column added once; a duplicate-column error means it is already there. */
export const MEDICINE_EVENTS_MIGRATE = 'ALTER TABLE medicine_events ADD COLUMN slot TEXT';

export interface MedicineEventsTable {
  list(patientId: string): Promise<MedicineEvent[]>;
  add(event: MedicineEvent): Promise<void>;
}

interface Row { id: string; patient_id: string; medicine_id: string; kind: MedicineEvent['kind']; at: string; slot: string | null }

export function sqliteMedicineEvents(sql: Sql): MedicineEventsTable {
  return {
    async list(patientId) {
      const rows = await sql.all<Row>('SELECT * FROM medicine_events WHERE patient_id = ? ORDER BY at DESC', [patientId]);
      return rows.map((r) => ({ id: r.id, patientId: r.patient_id, medicineId: r.medicine_id, kind: r.kind, at: r.at, slot: r.slot ?? null }));
    },
    add: (e) => sql.run('INSERT OR REPLACE INTO medicine_events (id, patient_id, medicine_id, kind, at, slot) VALUES (?,?,?,?,?,?)', [e.id, e.patientId, e.medicineId, e.kind, e.at, e.slot]).then(() => undefined),
  };
}
