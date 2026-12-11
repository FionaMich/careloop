import { extraDoseHelp, missedDoseHelp } from './missedDose';
import type { MedicineResponse } from './types';

const base: MedicineResponse = { id: 'm', patientId: 'p', name: 'Amlodipine', dose: '5 mg', schedule: 'Fixed', timesOfDay: ['08:00:00'], highRisk: false };
const noon = new Date(2026, 11, 9, 12, 0);

test('EC-REC-003 warfarin goes to the care team with no dose advice, even though a public leaflet has a rule', () => {
  expect(missedDoseHelp({ ...base, name: 'Warfarin', highRisk: true }, noon)).toEqual({ kind: 'care-team', why: 'high-risk' });
});

test('EC-REC-003 a tapering dose goes to the care team', () => {
  expect(missedDoseHelp({ ...base, name: 'Prednisolone', schedule: 'Tapering', timesOfDay: [] }, noon).kind).toBe('care-team');
});

test('EC-MOB-002 refuses to advise on a medicine with no approved rule', () => {
  expect(missedDoseHelp({ ...base, name: 'Bisoprolol' }, noon)).toEqual({ kind: 'care-team', why: 'no-approved-rule' });
});

test('an approved rule comes with its source and the next dose time, and always forbids a double dose', () => {
  const help = missedDoseHelp({ ...base, name: 'Amlodipine 5 mg tablets' }, noon);
  expect(help.kind).toBe('rule');
  if (help.kind !== 'rule') return;
  expect(help.rule.source.url).toContain('nhs.uk/medicines/amlodipine');
  expect(help.rule.steps.at(-1)).toMatch(/Never take two doses/);
  expect(help.next).toEqual(new Date(2026, 11, 10, 8, 0));
});

test('metformin twice a day uses the more-than-once-a-day rule', () => {
  const help = missedDoseHelp({ ...base, name: 'Metformin', timesOfDay: ['08:00:00', '20:00:00'] }, noon);
  expect(help.kind === 'rule' && help.rule.steps[0]).toMatch(/^If your next dose is nearly due/);
});

test('EC-MOB-001 a reported extra dose always goes to a person', () => {
  expect(extraDoseHelp()).toEqual({ kind: 'care-team', why: 'extra-dose' });
});
