import type { LocalReading, MedicineEvent, ReadingView } from '../domain/types';

/** Readings are append-only: union by id, and a copy the server already has is marked synced. No conflict can arise. */
export function mergeReadings(local: LocalReading[], server: ReadingView[], now = new Date()): LocalReading[] {
  const byId = new Map(local.map((r) => [r.id, r]));
  for (const s of server) {
    const existing = byId.get(s.id);
    byId.set(s.id, {
      id: s.id,
      patientId: s.patientId,
      kind: s.kind,
      systolic: s.systolic ?? undefined,
      diastolic: s.diastolic ?? undefined,
      value: s.value ?? undefined,
      unit: s.unit,
      recordedAt: s.recordedAt,
      source: s.source,
      syncedAt: existing?.syncedAt ?? now.toISOString(),
    });
  }
  return [...byId.values()].sort((a, b) => b.recordedAt.localeCompare(a.recordedAt));
}

/** Medicine events are last-writer-wins by device timestamp, per medicine: two phones tapping Taken then Missed settle on the later tap. */
export function latestEventPerMedicine(events: MedicineEvent[]): Map<string, MedicineEvent> {
  const latest = new Map<string, MedicineEvent>();
  for (const e of events) {
    const current = latest.get(e.medicineId);
    if (!current || e.at > current.at || (e.at === current.at && e.id > current.id)) latest.set(e.medicineId, e);
  }
  return latest;
}

/** The care plan (medicines, schedules) is server-wins: whatever the phone cached is replaced wholesale. */
export function applyServerCarePlan<T>(_local: T[], server: T[]): T[] {
  return server;
}
