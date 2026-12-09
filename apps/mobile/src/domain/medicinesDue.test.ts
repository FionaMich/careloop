import { doseStatuses } from './medicinesDue';
import type { MedicineEvent, MedicineResponse } from './types';

const metformin: MedicineResponse = { id: 'm1', patientId: 'p', name: 'Metformin', dose: '500 mg', schedule: 'Fixed', timesOfDay: ['08:00:00', '20:00:00'], highRisk: false };
const salbutamol: MedicineResponse = { ...metformin, id: 'm2', name: 'Salbutamol', schedule: 'AsNeeded', timesOfDay: [] };
const noon = new Date(2026, 11, 9, 12, 0);

test('a fixed-time medicine with nothing recorded is due for every time already reached today', () => {
  expect(doseStatuses([metformin], [], noon)[0].dueTimes).toEqual(['08:00']);
});

test('a dose recorded today clears the due list, and yesterday\'s record does not count', () => {
  const yesterday: MedicineEvent = { id: 'e0', patientId: 'p', medicineId: 'm1', kind: 'Taken', at: new Date(2026, 11, 8, 8, 0).toISOString() };
  const today: MedicineEvent = { ...yesterday, id: 'e1', at: new Date(2026, 11, 9, 8, 5).toISOString() };
  expect(doseStatuses([metformin], [yesterday], noon)[0]).toMatchObject({ today: null, dueTimes: ['08:00'] });
  expect(doseStatuses([metformin], [yesterday, today], noon)[0]).toMatchObject({ today, dueTimes: [] });
});

test('an as-needed medicine is never due', () => {
  expect(doseStatuses([salbutamol], [], noon)[0].dueTimes).toEqual([]);
});
