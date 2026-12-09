import type { RecordReadingRequest } from './types';

export const EMERGENCY_MESSAGE = 'Call 911 or your care team now';

/**
 * On-device red-flag rules. A flagged reading shows the emergency banner and never reaches the assistant.
 * Returns the reason, or null when the reading is not a red flag.
 */
export function redFlag(r: Pick<RecordReadingRequest, 'kind' | 'systolic' | 'diastolic' | 'value'>): string | null {
  switch (r.kind) {
    case 'BloodPressure':
      if ((r.systolic ?? 0) >= 180 || (r.diastolic ?? 0) >= 120) return 'Blood pressure 180/120 or higher';
      return null;
    case 'Glucose':
      if (r.value == null) return null;
      if (r.value < 3.0) return 'Glucose below 3.0 mmol/L';
      if (r.value > 25) return 'Glucose above 25 mmol/L';
      return null;
    case 'HeartRate':
      if (r.value == null) return null;
      if (r.value < 40) return 'Pulse below 40';
      if (r.value > 130) return 'Pulse above 130';
      return null;
    case 'Weight':
      return null;
  }
}
