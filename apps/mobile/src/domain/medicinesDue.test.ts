import { dayProgress, medicineDays, nextDose } from './medicinesDue';
import type { MedicineEvent, MedicineResponse } from './types';

const metformin: MedicineResponse = { id: 'm1', patientId: 'p', name: 'Metformin', dose: '500 mg', schedule: 'Fixed', timesOfDay: ['20:00:00', '08:00:00'], highRisk: false };
const salbutamol: MedicineResponse = { ...metformin, id: 'm2', name: 'Salbutamol', schedule: 'AsNeeded', timesOfDay: [] };
const noon = new Date(2026, 11, 9, 12, 0);
const event = (over: Partial<MedicineEvent>): MedicineEvent => ({ id: 'e', patientId: 'p', medicineId: 'm1', kind: 'Taken', slot: '08:00', at: new Date(2026, 11, 9, 8, 5).toISOString(), ...over });

test('each scheduled time is its own dose: the morning one is due at noon and the evening one is still later', () => {
  expect(medicineDays([metformin], [], noon)[0].slots.map((s) => [s.time, s.state])).toEqual([['08:00', 'due'], ['20:00', 'later']]);
});

test('EC-MOB-003 taking the morning dose does not mark the evening dose as taken', () => {
  const evening = new Date(2026, 11, 9, 21, 0);
  const states = medicineDays([metformin], [event({})], evening)[0].slots.map((s) => s.state);
  expect(states).toEqual(['taken', 'due']);
});

test('yesterday\'s record does not count today', () => {
  const yesterday = event({ at: new Date(2026, 11, 8, 8, 0).toISOString() });
  expect(medicineDays([metformin], [yesterday], noon)[0].slots[0].state).toBe('due');
});

test('the later tap wins for a dose, so Missed then Taken shows taken', () => {
  const missed = event({ id: 'e1', kind: 'Missed', at: new Date(2026, 11, 9, 8, 30).toISOString() });
  const taken = event({ id: 'e2', kind: 'Taken', at: new Date(2026, 11, 9, 9, 0).toISOString() });
  expect(medicineDays([metformin], [taken, missed], noon)[0].slots[0].state).toBe('taken');
});

test('an as-needed medicine is never due, and its doses are listed as unscheduled', () => {
  const day = medicineDays([salbutamol], [event({ medicineId: 'm2', slot: null })], noon)[0];
  expect(day.slots).toEqual([]);
  expect(day.unscheduled).toHaveLength(1);
});

test('progress counts only doses already reached', () => {
  expect(dayProgress(medicineDays([metformin], [event({})], noon))).toEqual({ taken: 1, reached: 1, total: 2 });
});

test('the next dose is later today, or the first time tomorrow once today\'s are past', () => {
  expect(nextDose(metformin, noon)).toEqual(new Date(2026, 11, 9, 20, 0));
  expect(nextDose(metformin, new Date(2026, 11, 9, 21, 0))).toEqual(new Date(2026, 11, 10, 8, 0));
  expect(nextDose(salbutamol, noon)).toBeNull();
});
