// Wire shapes match services/readings ReadingsApi.cs and services/care-record CareRecordApi.cs exactly.
// Enums travel as strings (JsonStringEnumConverter on every service).

export type ReadingKind = 'BloodPressure' | 'Glucose' | 'Weight' | 'HeartRate';
export type ReadingSource = 'Home' | 'Device';

export const UNIT: Record<ReadingKind, string> = {
  BloodPressure: 'mmHg',
  Glucose: 'mmol/L',
  Weight: 'kg',
  HeartRate: 'bpm',
};

export const KIND_LABEL: Record<ReadingKind, string> = {
  BloodPressure: 'Blood pressure',
  Glucose: 'Glucose',
  Weight: 'Weight',
  HeartRate: 'Pulse',
};

/** POST /readings/v1/readings. The client-chosen id is the idempotency key: a retry gets 200, never a second row. */
export interface RecordReadingRequest {
  id: string;
  patientId: string;
  kind: ReadingKind;
  systolic?: number;
  diastolic?: number;
  value?: number;
  unit: string;
  recordedAt: string;
  source: ReadingSource;
}

export interface ReadingView {
  id: string;
  patientId: string;
  kind: ReadingKind;
  systolic: number | null;
  diastolic: number | null;
  value: number | null;
  unit: string;
  recordedAt: string;
  source: ReadingSource;
  receivedAt: string;
}

export type AlertStatus = 'Raised' | 'Acknowledged' | 'Closed';

export interface AlertView {
  id: string;
  patientId: string;
  kind: ReadingKind;
  status: AlertStatus;
  observedValue: number;
  tier: 'Low' | 'Medium' | 'High' | null;
  raisedAt: string;
  acknowledgedAt: string | null;
  closedAt: string | null;
}

export type ScheduleKind = 'Fixed' | 'AsNeeded' | 'Tapering';

export interface MedicineResponse {
  id: string;
  patientId: string;
  name: string;
  dose: string;
  schedule: ScheduleKind;
  timesOfDay: string[];
  highRisk: boolean;
}

export interface PatientResponse {
  id: string;
  mrn: string;
  givenName: string;
  familyName: string;
  enrolments: { programme: 'Hypertension' | 'Diabetes' | 'HeartFailure'; tier: 'Low' | 'Medium' | 'High' }[];
}

/** A reading as the phone holds it: the request plus whether the server has it. */
export interface LocalReading extends RecordReadingRequest {
  syncedAt: string | null;
}

/** Extra means the patient reports taking more than prescribed; it is recorded and always routed to a person. */
export type MedicineEventKind = 'Taken' | 'Missed' | 'Extra';

export interface MedicineEvent {
  id: string;
  patientId: string;
  medicineId: string;
  kind: MedicineEventKind;
  /** The scheduled time (HH:mm) this event answers, for fixed schedules; null for as-needed, tapering and extra doses. */
  slot: string | null;
  /** Device clock at the moment of the tap. Last writer by this timestamp wins. */
  at: string;
}

export interface CheckIn {
  id: string;
  patientId: string;
  at: string;
  feeling: 'Better' | 'Same' | 'Worse';
  breathless: boolean;
  swollenAnkles: boolean;
  missedDoses: boolean;
  note: string;
}
