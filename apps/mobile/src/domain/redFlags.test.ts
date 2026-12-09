import { redFlag } from './redFlags';

describe('redFlag', () => {
  test.each([
    [{ kind: 'BloodPressure', systolic: 180, diastolic: 80 }, true],
    [{ kind: 'BloodPressure', systolic: 179, diastolic: 119 }, false],
    [{ kind: 'BloodPressure', systolic: 120, diastolic: 120 }, true],
    [{ kind: 'Glucose', value: 2.9 }, true],
    [{ kind: 'Glucose', value: 3.0 }, false],
    [{ kind: 'Glucose', value: 25 }, false],
    [{ kind: 'Glucose', value: 25.1 }, true],
    [{ kind: 'HeartRate', value: 39 }, true],
    [{ kind: 'HeartRate', value: 40 }, false],
    [{ kind: 'HeartRate', value: 130 }, false],
    [{ kind: 'HeartRate', value: 131 }, true],
    [{ kind: 'Weight', value: 400 }, false],
  ] as const)('%j flags: %s', (reading, expected) => {
    expect(redFlag(reading) !== null).toBe(expected);
  });

  test('a flag names the reason in plain words', () => {
    expect(redFlag({ kind: 'Glucose', value: 2 })).toBe('Glucose below 3.0 mmol/L');
  });
});
