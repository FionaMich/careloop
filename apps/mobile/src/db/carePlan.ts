// Conflict rule: the care plan (medicines, doses, schedules) is server-wins. The phone only caches it; every pull replaces the cache wholesale.
import type { MedicineResponse } from '../domain/types';
import type { Sql } from './sql';

export const CARE_PLAN_DDL = `CREATE TABLE IF NOT EXISTS medicines (
  id TEXT PRIMARY KEY, patient_id TEXT NOT NULL, name TEXT NOT NULL, dose TEXT NOT NULL, schedule TEXT NOT NULL, times_of_day TEXT NOT NULL, high_risk INTEGER NOT NULL)`;

export interface CarePlanTable {
  medicines(patientId: string): Promise<MedicineResponse[]>;
  replaceMedicines(patientId: string, medicines: MedicineResponse[]): Promise<void>;
}

interface Row { id: string; patient_id: string; name: string; dose: string; schedule: MedicineResponse['schedule']; times_of_day: string; high_risk: number }

export function sqliteCarePlan(sql: Sql): CarePlanTable {
  return {
    async medicines(patientId) {
      const rows = await sql.all<Row>('SELECT * FROM medicines WHERE patient_id = ? ORDER BY name', [patientId]);
      return rows.map((r) => ({
        id: r.id, patientId: r.patient_id, name: r.name, dose: r.dose, schedule: r.schedule, timesOfDay: JSON.parse(r.times_of_day), highRisk: r.high_risk === 1,
      }));
    },
    async replaceMedicines(patientId, medicines) {
      await sql.run('DELETE FROM medicines WHERE patient_id = ?', [patientId]);
      for (const m of medicines) {
        await sql.run('INSERT INTO medicines VALUES (?,?,?,?,?,?,?)', [m.id, m.patientId, m.name, m.dose, m.schedule, JSON.stringify(m.timesOfDay), m.highRisk ? 1 : 0]);
      }
    },
  };
}
