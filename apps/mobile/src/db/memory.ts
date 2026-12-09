import type { CheckIn, LocalReading, MedicineEvent, MedicineResponse } from '../domain/types';
import { MemoryOutbox } from '../sync/queue';
import type { Db } from './index';

/** In-memory tables with the same conflict rules, for the web preview (no SQLite) and for tests. */
export function memoryDb(): Db {
  const readings = new Map<string, LocalReading>();
  const events = new Map<string, MedicineEvent>();
  const medicines = new Map<string, MedicineResponse>();
  const checkIns = new Map<string, CheckIn>();
  const outbox = new MemoryOutbox();
  const forPatient = <T extends { patientId: string }>(m: Map<string, T>, patientId: string) => [...m.values()].filter((x) => x.patientId === patientId);
  return {
    readings: {
      list: async (p) => forPatient(readings, p).sort((a, b) => b.recordedAt.localeCompare(a.recordedAt)),
      upsertMany: async (rs) => rs.forEach((r) => readings.set(r.id, r)),
    },
    medicineEvents: {
      list: async (p) => forPatient(events, p).sort((a, b) => b.at.localeCompare(a.at)),
      add: async (e) => void events.set(e.id, e),
    },
    carePlan: {
      medicines: async (p) => forPatient(medicines, p).sort((a, b) => a.name.localeCompare(b.name)),
      replaceMedicines: async (p, ms) => {
        forPatient(medicines, p).forEach((m) => medicines.delete(m.id));
        ms.forEach((m) => medicines.set(m.id, m));
      },
    },
    checkIns: {
      list: async (p) => forPatient(checkIns, p).sort((a, b) => b.at.localeCompare(a.at)),
      add: async (c) => void checkIns.set(c.id, c),
    },
    outbox,
    wipe: async () => {
      readings.clear();
      events.clear();
      medicines.clear();
      checkIns.clear();
      for (const i of await outbox.all()) await outbox.remove(i.id);
    },
  };
}
