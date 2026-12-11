import { doseKey, latestEventPerDose } from '../sync/conflicts';
import type { MedicineEvent, MedicineResponse } from './types';

/** taken and missed are what the patient recorded; due is a time already reached with nothing recorded; later is still ahead today. */
export type SlotState = 'taken' | 'missed' | 'due' | 'later';

export interface DoseSlot {
  time: string;
  state: SlotState;
  event: MedicineEvent | null;
}

export interface MedicineDay {
  medicine: MedicineResponse;
  /** One slot per scheduled time, in order. Empty for as-needed and tapering medicines, which are never "due". */
  slots: DoseSlot[];
  /** Doses recorded today without a slot: as-needed doses taken, and any extra dose reported. */
  unscheduled: MedicineEvent[];
}

const hhmm = (d: Date) => `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
const startOfDay = (d: Date) => new Date(d.getFullYear(), d.getMonth(), d.getDate());
export const scheduledTimes = (m: MedicineResponse) => (m.schedule === 'Fixed' ? m.timesOfDay.map((x) => x.slice(0, 5)).sort() : []);

export function medicineDays(medicines: MedicineResponse[], events: MedicineEvent[], now = new Date()): MedicineDay[] {
  const today = events.filter((e) => new Date(e.at) >= startOfDay(now));
  const latest = latestEventPerDose(today);
  const clock = hhmm(now);
  return medicines.map((medicine) => ({
    medicine,
    slots: scheduledTimes(medicine).map((time) => {
      const event = latest.get(doseKey(medicine.id, time)) ?? null;
      const state: SlotState = event?.kind === 'Taken' ? 'taken' : event?.kind === 'Missed' ? 'missed' : time <= clock ? 'due' : 'later';
      return { time, state, event };
    }),
    unscheduled: today.filter((e) => e.medicineId === medicine.id && e.slot === null).sort((a, b) => b.at.localeCompare(a.at)),
  }));
}

/** Today's scheduled doses taken out of those already reached. A dose still ahead today does not count against anyone. */
export function dayProgress(days: MedicineDay[]) {
  const reached = days.flatMap((d) => d.slots).filter((s) => s.state !== 'later');
  return { taken: reached.filter((s) => s.state === 'taken').length, reached: reached.length, total: days.reduce((n, d) => n + d.slots.length, 0) };
}

/** The next scheduled dose after now, today or tomorrow; null when the medicine has no fixed times. */
export function nextDose(medicine: MedicineResponse, now = new Date()): Date | null {
  const times = scheduledTimes(medicine);
  if (times.length === 0) return null;
  const clock = hhmm(now);
  const later = times.find((t) => t > clock);
  const [h, m] = (later ?? times[0]).split(':').map(Number);
  const at = startOfDay(now);
  if (!later) at.setDate(at.getDate() + 1);
  at.setHours(h, m);
  return at;
}
