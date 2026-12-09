// Response shapes mirror the services' Api/*.cs records. JSON is camelCase and enums are names (JsonStringEnumConverter).

export type Programme = 'Hypertension' | 'Diabetes' | 'HeartFailure';
export type Tier = 'Low' | 'Medium' | 'High';
export type Sex = 'Female' | 'Male' | 'Other' | 'Unknown';
export type ReadingKind = 'BloodPressure' | 'Glucose' | 'Weight' | 'HeartRate';
export type AlertStatus = 'Raised' | 'Acknowledged' | 'Closed';
export type Priority = 'Low' | 'Medium' | 'High' | 'Urgent';
export type CaseState = 'Open' | 'InProgress' | 'Closed';

// care-record: PatientResponse, MedicineResponse
export interface Patient {
  id: string;
  mrn: string;
  givenName: string;
  familyName: string;
  birthDate: string;
  sex: Sex;
  email: string | null;
  deceasedAt: string | null;
  enrolments: { id: string; programme: Programme; tier: Tier; enrolledAt: string }[];
}
export interface Medicine {
  id: string;
  patientId: string;
  name: string;
  dose: string;
  schedule: 'Fixed' | 'AsNeeded' | 'Tapering';
  timesOfDay: string[];
  highRisk: boolean;
}

// readings: ReadingView, AlertView
export interface Reading {
  id: string;
  patientId: string;
  kind: ReadingKind;
  systolic: number | null;
  diastolic: number | null;
  value: number | null;
  unit: string;
  recordedAt: string;
  source: 'Home' | 'Device';
  receivedAt: string;
}
export interface Alert {
  id: string;
  patientId: string;
  kind: ReadingKind;
  status: AlertStatus;
  thresholdId: string;
  readingId: string;
  observedValue: number;
  tier: Tier | null;
  raisedAt: string;
  acknowledgedAt: string | null;
  closedAt: string | null;
  readingIds: string[];
}

// care-coordination: CaseView, ReasonView
export interface Reason {
  id: string;
  kind: 'AlertRaised' | 'MissedCheckIn' | 'ReferralOverdue';
  sourceId: string;
  code: string;
  observedAt: string;
  alertClosed: boolean;
  acknowledged: boolean;
}
export interface Case {
  id: string;
  patientId: string;
  programme: string | null;
  tier: Tier | null;
  state: CaseState;
  priority: Priority;
  openedAt: string;
  closedAt: string | null;
  assignedTo: string | null;
  outcomeCode: string | null;
  reasons: Reason[];
}

// epic-integration does not exist yet. These shapes are this app's proposal; the section document lists them.
export interface EpicSummary {
  patientId: string;
  fetchedAt: string;
  stale: boolean;
  conditions: { display: string; onset: string | null }[];
  medications: { display: string }[];
  vitals: { display: string; value: string; effectiveAt: string }[];
  allergies: { display: string }[];
}
export interface SmartAuthorize { authorizeUrl: string }
export interface SmartCallback { patientId: string }

// RFC 9457 problem details, which the gateway and every service return for errors.
export interface Problem { type?: string; title?: string; status?: number; detail?: string; traceId?: string; errors?: Record<string, string[]> }

export class ApiError extends Error {
  constructor(public readonly status: number, public readonly problem: Problem) {
    super(problem.title ?? `Request failed (${status})`);
  }
}

const base = (import.meta.env.VITE_API_BASE_URL as string | undefined) ?? 'http://localhost:8080';

async function get<T>(path: string): Promise<T> {
  const response = await fetch(base + path, { headers: { Accept: 'application/json' } });
  if (response.ok) return response.json() as Promise<T>;
  const problem: Problem = await response.json().catch(() => ({ title: response.statusText }));
  throw new ApiError(response.status, problem);
}

const q = (params: Record<string, string>) => '?' + new URLSearchParams(params).toString();

export const api = {
  patient: (id: string) => get<Patient>(`/care-record/v1/patients/${id}`),
  medicines: (id: string) => get<Medicine[]>(`/care-record/v1/patients/${id}/medicines`),
  readings: (id: string) => get<Reading[]>(`/readings/v1/patients/${id}/readings`),
  alerts: (id: string) => get<Alert[]>(`/readings/v1/patients/${id}/alerts`),
  worklist: () => get<Case[]>('/care-coordination/v1/worklist'),
  case: (id: string) => get<Case>(`/care-coordination/v1/cases/${id}`),
  epicSummary: (id: string) => get<EpicSummary>(`/epic-integration/v1/patients/${id}/epic/summary`),
  smartAuthorize: (iss: string, launch: string, patientId: string) =>
    get<SmartAuthorize>('/epic-integration/v1/smart/authorize' + q({ iss, launch, patientId })),
  smartCallback: (code: string, state: string) => get<SmartCallback>('/epic-integration/v1/smart/callback' + q({ code, state })),
};
