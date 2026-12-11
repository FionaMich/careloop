import type { LocalReading, MedicineEvent, ReadingView } from '../domain/types';
import { applyServerCarePlan, doseKey, latestEventPerDose, mergeReadings } from './conflicts';

const local: LocalReading = {
  id: 'r1', patientId: 'p', kind: 'Glucose', value: 6.1, unit: 'mmol/L', recordedAt: '2026-12-09T08:00:00Z', source: 'Home', syncedAt: null,
};
const server: ReadingView = {
  id: 'r1', patientId: 'p', kind: 'Glucose', systolic: null, diastolic: null, value: 6.1, unit: 'mmol/L',
  recordedAt: '2026-12-09T08:00:00Z', source: 'Home', receivedAt: '2026-12-09T08:00:05Z',
};

describe('readings are append-only', () => {
  test('a local reading the server now holds is marked synced, and unknown server readings are added', () => {
    const merged = mergeReadings([local], [server, { ...server, id: 'r2', recordedAt: '2026-12-09T09:00:00Z' }], new Date('2026-12-09T10:00:00Z'));
    expect(merged.map((r) => r.id)).toEqual(['r2', 'r1']);
    expect(merged[1].syncedAt).toBe('2026-12-09T10:00:00.000Z');
  });

  test('a reading still only on the phone is kept', () => {
    expect(mergeReadings([local], [])).toEqual([local]);
  });
});

describe('medicine events are last-writer-wins by device timestamp', () => {
  const taken: MedicineEvent = { id: 'e1', patientId: 'p', medicineId: 'm', kind: 'Taken', slot: '08:00', at: '2026-12-09T08:00:00Z' };
  const missed: MedicineEvent = { id: 'e2', patientId: 'p', medicineId: 'm', kind: 'Missed', slot: '08:00', at: '2026-12-09T08:05:00Z' };

  test('the later tap wins whatever order the events arrive in', () => {
    expect(latestEventPerDose([missed, taken]).get(doseKey('m', '08:00'))).toBe(missed);
    expect(latestEventPerDose([taken, missed]).get(doseKey('m', '08:00'))).toBe(missed);
  });

  test('an identical timestamp settles deterministically by id', () => {
    const tie = { ...taken, id: 'e0', at: missed.at };
    expect(latestEventPerDose([missed, tie]).get(doseKey('m', '08:00'))).toBe(missed);
  });
});

test('the care plan is server-wins', () => {
  expect(applyServerCarePlan([{ id: 'stale' }], [{ id: 'fresh' }])).toEqual([{ id: 'fresh' }]);
});
