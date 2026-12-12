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

// care-record: StoredReviewResponse, one openEHR composition in EHRbase
export interface StoredReview { compositionUid: string; measuredAt: string; systolic: number; diastolic: number }
export interface ReviewInput { systolic: number | null; diastolic: number | null; measuredAt: string }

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

// care-coordination: SankeyView. Counts only, no ids, so the chart can never show who a patient is.
export type JourneyStage = 'programme' | 'tier' | 'reason' | 'priority' | 'contact' | 'state';
export interface JourneyNode { id: string; stage: JourneyStage; label: string; value: number }
export interface JourneyLink { source: string; target: string; value: number }
// One complete route through every stage and how many cases took it; counts only, never an id.
export interface JourneyPath { nodes: string[]; count: number }
export interface JourneySankey {
  generatedAt: string;
  window: { from: string; to: string };
  patients: number;
  cases: number;
  medianHoursToFirstContact: number | null;
  stages: JourneyStage[];
  nodes: JourneyNode[];
  links: JourneyLink[];
  paths: JourneyPath[];
}

// Shapes copied from epic-integration: SummaryView and FhirSummary in Api/EpicIntegrationApi.cs and Domain/FhirSummary.cs.
export interface CodedItem { system: string | null; code: string | null; display: string | null }
export interface EpicSummary {
  patientId: string;
  epicPatientId: string;
  syncedAt: string;
  stale: boolean;
  summary: {
    conditions: { id: string; code: CodedItem; clinicalStatus: string | null; onsetDate: string | null }[];
    medications: { id: string; medication: CodedItem; status: string | null; authoredOn: string | null; dosage: string | null }[];
    vitals: { loinc: string; name: string; value: number | null; systolic: number | null; diastolic: number | null; unit: string | null; effectiveAt: string | null }[];
    allergies: { id: string; code: CodedItem; clinicalStatus: string | null; criticality: string | null }[];
  };
}
// GET smart/callback returns the LinkView; only patientId is needed here.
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

async function post<T>(path: string, body: unknown): Promise<T> {
  const response = await fetch(base + path, { method: 'POST', headers: { Accept: 'application/json', 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  if (response.ok) return response.json() as Promise<T>;
  const problem: Problem = await response.json().catch(() => ({ title: response.statusText }));
  throw new ApiError(response.status, problem);
}

const q = (params: Record<string, string>) => '?' + new URLSearchParams(params).toString();

export const api = {
  patient: (id: string) => get<Patient>(`/care-record/v1/patients/${id}`),
  medicines: (id: string) => get<Medicine[]>(`/care-record/v1/patients/${id}/medicines`),
  reviews: (id: string) => get<StoredReview[]>(`/care-record/v1/patients/${id}/reviews/blood-pressure`),
  recordReview: (id: string, review: ReviewInput) => post<StoredReview>(`/care-record/v1/patients/${id}/reviews/blood-pressure`, review),
  readings: (id: string) => get<Reading[]>(`/readings/v1/patients/${id}/readings`),
  alerts: (id: string) => get<Alert[]>(`/readings/v1/patients/${id}/alerts`),
  worklist: () => get<Case[]>('/care-coordination/v1/worklist'),
  case: (id: string) => get<Case>(`/care-coordination/v1/cases/${id}`),
  journeys: (days: number) => get<JourneySankey>('/care-coordination/v1/journeys/sankey' + q({ days: String(days) })),
  epicSummary: (id: string) => get<EpicSummary>(`/epic-integration/v1/patients/${id}/epic/summary`),
  // The backend answers with a redirect to Epic's authorize endpoint, so the browser navigates to it rather than fetching.
  // No launch token means a standalone launch: the user signs in on Epic's page, and epicPatient names the chart to link,
  // because Epic's token names no patient then. The backend links it only after Epic lets the new token read that chart.
  smartAuthorizeUrl: (iss: string, launch: string | null, patientId: string, epicPatient?: string) =>
    (import.meta.env.VITE_MOCK === '1' ? location.origin : base) + '/epic-integration/v1/smart/authorize' +
    q(launch ? { iss, launch, patientId } : { iss, patientId, ...(epicPatient ? { epicPatient } : {}) }),
  smartCallback: (code: string, state: string) => get<SmartCallback>('/epic-integration/v1/smart/callback' + q({ code, state })),
};
