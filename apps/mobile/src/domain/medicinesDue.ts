import { latestEventPerMedicine } from '../sync/conflicts';
import type { MedicineEvent, MedicineResponse } from './types';

export interface DoseStatus {
  medicine: MedicineResponse;
  /** The latest Taken or Missed recorded today, or null when nothing has been recorded today. */
  today: MedicineEvent | null;
  /** Fixed times (HH:mm) already reached today with nothing recorded. As-needed and tapering medicines are never "due". */
  dueTimes: string[];
}

export function doseStatuses(medicines: MedicineResponse[], events: MedicineEvent[], now = new Date()): DoseStatus[] {
  const dayStart = new Date(now);
  dayStart.setHours(0, 0, 0, 0);
  const todayEvents = events.filter((e) => new Date(e.at) >= dayStart);
  const latest = latestEventPerMedicine(todayEvents);
  const clock = `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`;
  return medicines.map((medicine) => {
    const today = latest.get(medicine.id) ?? null;
    const dueTimes = medicine.schedule === 'Fixed' && !today ? medicine.timesOfDay.map((x) => x.slice(0, 5)).filter((x) => x <= clock) : [];
    return { medicine, today, dueTimes };
  });
}
