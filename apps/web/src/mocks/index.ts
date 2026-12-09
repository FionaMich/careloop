import type { Alert, Case, EpicSummary, Medicine, Patient, Reading } from '../api';

// Named synthetic personas, the same ones the care-record seeder loads. Ids here are fixed for the fixtures only;
// the seeder draws its own from its seed.
export const RUTH = '0f4c1a2e-0001-4000-8000-000000000001';
export const DANIEL = '0f4c1a2e-0002-4000-8000-000000000002';
export const AMINA = '0f4c1a2e-0003-4000-8000-000000000003';

const day = (n: number, h = 8) => new Date(Date.UTC(2026, 11, 9 - n, h)).toISOString();

export const patients: Record<string, Patient> = {
  [RUTH]: { id: RUTH, mrn: 'SYN-0001', givenName: 'Ruth', familyName: 'Wanjiru', birthDate: '1954-03-14', sex: 'Female', email: null, deceasedAt: null, enrolments: [{ id: 'e1', programme: 'HeartFailure', tier: 'High', enrolledAt: day(90) }] },
  [DANIEL]: { id: DANIEL, mrn: 'SYN-0002', givenName: 'Daniel', familyName: 'Okafor', birthDate: '1968-07-22', sex: 'Male', email: null, deceasedAt: null, enrolments: [{ id: 'e2', programme: 'Hypertension', tier: 'Medium', enrolledAt: day(60) }] },
  [AMINA]: { id: AMINA, mrn: 'SYN-0003', givenName: 'Amina', familyName: 'Hassan', birthDate: '1981-05-02', sex: 'Female', email: null, deceasedAt: null, enrolments: [{ id: 'e3', programme: 'Diabetes', tier: 'Low', enrolledAt: day(30) }] },
};

export const medicines: Record<string, Medicine[]> = {
  [RUTH]: [
    { id: 'm1', patientId: RUTH, name: 'Warfarin', dose: '5 mg', schedule: 'Fixed', timesOfDay: ['18:00:00'], highRisk: true },
    { id: 'm2', patientId: RUTH, name: 'Furosemide', dose: '40 mg', schedule: 'Fixed', timesOfDay: ['08:00:00'], highRisk: false },
  ],
  [DANIEL]: [{ id: 'm3', patientId: DANIEL, name: 'Amlodipine', dose: '5 mg', schedule: 'Fixed', timesOfDay: ['08:00:00'], highRisk: false }],
  [AMINA]: [{ id: 'm4', patientId: AMINA, name: 'Metformin', dose: '500 mg', schedule: 'Fixed', timesOfDay: ['08:00:00', '20:00:00'], highRisk: false }],
};

const weight = (id: string, n: number, kg: number): Reading => ({ id: `${id}-w${n}`, patientId: id, kind: 'Weight', systolic: null, diastolic: null, value: kg, unit: 'kg', recordedAt: day(n, 7), source: 'Home', receivedAt: day(n, 7) });
const bp = (id: string, n: number, s: number, d: number): Reading => ({ id: `${id}-bp${n}`, patientId: id, kind: 'BloodPressure', systolic: s, diastolic: d, value: null, unit: 'mmHg', recordedAt: day(n, 8), source: 'Home', receivedAt: day(n, 8) });
const glucose = (id: string, n: number, v: number): Reading => ({ id: `${id}-g${n}`, patientId: id, kind: 'Glucose', systolic: null, diastolic: null, value: v, unit: 'mmol/L', recordedAt: day(n, 7), source: 'Device', receivedAt: day(n, 7) });

export const readings: Record<string, Reading[]> = {
  [RUTH]: [weight(RUTH, 6, 71.2), weight(RUTH, 5, 71.4), weight(RUTH, 4, 71.9), weight(RUTH, 3, 72.6), weight(RUTH, 2, 73.3), weight(RUTH, 1, 73.8), bp(RUTH, 1, 128, 78)],
  [DANIEL]: [bp(DANIEL, 5, 142, 91), bp(DANIEL, 4, 148, 94), bp(DANIEL, 3, 151, 96), bp(DANIEL, 2, 149, 95), bp(DANIEL, 1, 153, 97)],
  [AMINA]: [glucose(AMINA, 4, 6.1), glucose(AMINA, 3, 5.8), glucose(AMINA, 2, 6.4), glucose(AMINA, 1, 5.9)],
};

export const alerts: Record<string, Alert[]> = {
  [RUTH]: [{ id: 'a1', patientId: RUTH, kind: 'Weight', status: 'Raised', thresholdId: 't-hf-weight', readingId: `${RUTH}-w1`, observedValue: 2.6, tier: 'High', raisedAt: day(1, 7), acknowledgedAt: null, closedAt: null, readingIds: [`${RUTH}-w2`, `${RUTH}-w1`] }],
  [DANIEL]: [{ id: 'a2', patientId: DANIEL, kind: 'BloodPressure', status: 'Acknowledged', thresholdId: 't-htn-sys', readingId: `${DANIEL}-bp3`, observedValue: 153, tier: 'Medium', raisedAt: day(3, 8), acknowledgedAt: day(2, 10), closedAt: null, readingIds: [`${DANIEL}-bp3`, `${DANIEL}-bp2`, `${DANIEL}-bp1`] }],
  [AMINA]: [],
};

export const cases: Case[] = [
  { id: 'c1', patientId: RUTH, programme: 'HeartFailure', tier: 'High', state: 'Open', priority: 'Urgent', openedAt: day(1, 7), closedAt: null, assignedTo: null, outcomeCode: null,
    reasons: [{ id: 'r1', kind: 'AlertRaised', sourceId: 'a1', code: 'weight-rise-within-days', observedAt: day(1, 7), alertClosed: false, acknowledged: false }] },
  { id: 'c2', patientId: DANIEL, programme: 'Hypertension', tier: 'Medium', state: 'InProgress', priority: 'High', openedAt: day(3, 8), closedAt: null, assignedTo: 'nurse-01', outcomeCode: null,
    reasons: [
      { id: 'r2', kind: 'AlertRaised', sourceId: 'a2', code: 'systolic-outside-range', observedAt: day(3, 8), alertClosed: false, acknowledged: true },
      { id: 'r3', kind: 'MissedCheckIn', sourceId: 'ci-1', code: 'weekly-check-in-missed', observedAt: day(2, 9), alertClosed: false, acknowledged: false },
    ] },
  { id: 'c3', patientId: AMINA, programme: 'Diabetes', tier: 'Low', state: 'Open', priority: 'Low', openedAt: day(6, 9), closedAt: null, assignedTo: null, outcomeCode: null,
    reasons: [{ id: 'r4', kind: 'ReferralOverdue', sourceId: 'ref-1', code: 'retinal-screening-overdue', observedAt: day(6, 9), alertClosed: false, acknowledged: false }] },
];

export const epic: Record<string, EpicSummary> = {
  [RUTH]: { patientId: RUTH, fetchedAt: day(2, 6), stale: true,
    conditions: [{ display: 'Chronic heart failure (NYHA class II)', onset: '2021-02-10' }, { display: 'Atrial fibrillation', onset: '2020-11-03' }],
    medications: [{ display: 'Warfarin 5 mg tablet, once daily' }, { display: 'Furosemide 40 mg tablet, once daily' }],
    vitals: [{ display: 'INR', value: '2.4', effectiveAt: day(14) }, { display: 'Blood pressure', value: '126/80 mmHg', effectiveAt: day(14) }],
    allergies: [{ display: 'Penicillin (rash)' }] },
  [DANIEL]: { patientId: DANIEL, fetchedAt: day(0, 7), stale: false,
    conditions: [{ display: 'Essential hypertension', onset: '2019-06-18' }],
    medications: [{ display: 'Amlodipine 5 mg tablet, once daily' }],
    vitals: [{ display: 'Blood pressure', value: '144/92 mmHg', effectiveAt: day(21) }],
    allergies: [] },
  [AMINA]: { patientId: AMINA, fetchedAt: day(0, 7), stale: false,
    conditions: [{ display: 'Type 2 diabetes mellitus', onset: '2023-01-09' }],
    medications: [{ display: 'Metformin 500 mg tablet, twice daily' }],
    vitals: [{ display: 'HbA1c', value: '52 mmol/mol', effectiveAt: day(40) }],
    allergies: [] },
};

type Handler = (m: RegExpMatchArray, url: URL) => unknown | undefined;
const ok = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'content-type': 'application/json' } });
const notFound = () => new Response(JSON.stringify({ title: 'Not Found', status: 404 }), { status: 404, headers: { 'content-type': 'application/problem+json' } });

// One row per endpoint the app calls; the regex is the route, the handler returns the body or undefined for 404.
const routes: [RegExp, Handler][] = [
  [/\/care-record\/v1\/patients\/([^/]+)\/medicines$/, (m) => medicines[m[1]]],
  [/\/care-record\/v1\/patients\/([^/]+)$/, (m) => patients[m[1]]],
  [/\/readings\/v1\/patients\/([^/]+)\/readings$/, (m) => readings[m[1]]],
  [/\/readings\/v1\/patients\/([^/]+)\/alerts$/, (m) => alerts[m[1]]],
  [/\/care-coordination\/v1\/worklist$/, () => cases],
  [/\/care-coordination\/v1\/cases\/([^/]+)$/, (m) => cases.find((c) => c.id === m[1])],
  [/\/epic-integration\/v1\/patients\/([^/]+)\/epic\/summary$/, (m) => epic[m[1]]],
  [/\/epic-integration\/v1\/smart\/authorize$/, (_, url) => ({ authorizeUrl: `${location.origin}/smart/callback?code=mock-code&state=${encodeURIComponent(url.searchParams.get('patientId') || RUTH)}` })],
  [/\/epic-integration\/v1\/smart\/callback$/, (_, url) => ({ patientId: url.searchParams.get('state') })],
];

export function installMockFetch() {
  const real = window.fetch.bind(window);
  window.fetch = async (input, init) => {
    const url = new URL(typeof input === 'string' ? input : input instanceof URL ? input.href : input.url, location.origin);
    for (const [pattern, handler] of routes) {
      const m = url.pathname.match(pattern);
      if (m) {
        await new Promise((r) => setTimeout(r, 120));
        const body = handler(m, url);
        return body === undefined ? notFound() : ok(body);
      }
    }
    return real(input, init);
  };
}
