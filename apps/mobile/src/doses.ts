import { useApp } from './app-state';
import type { MedicineEventKind, MedicineResponse } from './domain/types';
import { success } from './ui/haptics';

/** Record a dose against its scheduled slot (null for as-needed and extra doses), then refresh every screen. */
export function useRecordDose() {
  const { db, session, changed } = useApp();
  return async (medicine: MedicineResponse, slot: string | null, kind: MedicineEventKind) => {
    if (!db || !session) return;
    await db.medicineEvents.add({ id: crypto.randomUUID(), patientId: session.patientId, medicineId: medicine.id, kind, slot, at: new Date().toISOString() });
    if (kind === 'Taken') success();
    changed();
  };
}
