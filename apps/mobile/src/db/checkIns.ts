// Conflict rule: check-ins are append-only, like readings.
// shortcut: no server route takes check-ins yet, so they stay on the device; enqueue them when care-coordination gains one (section 09).
import type { CheckIn } from '../domain/types';
import type { Sql } from './sql';

export const CHECK_INS_DDL = `CREATE TABLE IF NOT EXISTS check_ins (
  id TEXT PRIMARY KEY, patient_id TEXT NOT NULL, at TEXT NOT NULL, feeling TEXT NOT NULL,
  breathless INTEGER NOT NULL, swollen_ankles INTEGER NOT NULL, missed_doses INTEGER NOT NULL, note TEXT NOT NULL)`;

export interface CheckInsTable {
  list(patientId: string): Promise<CheckIn[]>;
  add(checkIn: CheckIn): Promise<void>;
}

interface Row { id: string; patient_id: string; at: string; feeling: CheckIn['feeling']; breathless: number; swollen_ankles: number; missed_doses: number; note: string }

export function sqliteCheckIns(sql: Sql): CheckInsTable {
  return {
    async list(patientId) {
      const rows = await sql.all<Row>('SELECT * FROM check_ins WHERE patient_id = ? ORDER BY at DESC', [patientId]);
      return rows.map((r) => ({
        id: r.id, patientId: r.patient_id, at: r.at, feeling: r.feeling, breathless: r.breathless === 1, swollenAnkles: r.swollen_ankles === 1,
        missedDoses: r.missed_doses === 1, note: r.note,
      }));
    },
    add: (c) =>
      sql
        .run('INSERT OR REPLACE INTO check_ins VALUES (?,?,?,?,?,?,?,?)', [c.id, c.patientId, c.at, c.feeling, c.breathless ? 1 : 0, c.swollenAnkles ? 1 : 0, c.missedDoses ? 1 : 0, c.note])
        .then(() => undefined),
  };
}
