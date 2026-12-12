import type { Alert, StoredReview, Case, EpicSummary, JourneyNode, JourneyPath, JourneySankey, JourneyStage, Medicine, Patient, Reading } from '../api';
import { flowFrom } from '../journeyFlow';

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

// Synthetic cohort for the journey chart: 1,000 patients and a year of cases, drawn from a fixed seed with the same shape
// as care-coordination's CohortBackfill (programme mix, tier, alert kind, PriorityRules, response time by priority).
const stages: JourneyStage[] = ['programme', 'tier', 'reason', 'priority', 'contact', 'state'];
const rank: Record<string, number> = {
  'tier:High': 0, 'tier:Medium': 1, 'tier:Low': 2,
  'priority:Urgent': 0, 'priority:High': 1, 'priority:Medium': 2, 'priority:Low': 3,
  'contact:Within4Hours': 0, 'contact:SameDay': 1, 'contact:Within3Days': 2, 'contact:Over3Days': 3, 'contact:ClosedBeforeContact': 4, 'contact:AwaitingContact': 5,
};
const priorityRules: Record<string, Record<string, string>> = {
  High: { BloodPressure: 'Urgent', Weight: 'Urgent', Glucose: 'High', HeartRate: 'High' },
  Medium: { BloodPressure: 'High', Weight: 'High', Glucose: 'Medium', HeartRate: 'Medium' },
  Low: { BloodPressure: 'Medium', Weight: 'Medium', Glucose: 'Low', HeartRate: 'Low' },
};
const kinds: Record<string, [string, number][]> = {
  Hypertension: [['BloodPressure', 0.75], ['HeartRate', 0.15], ['Weight', 0.1]],
  Diabetes: [['Glucose', 0.7], ['BloodPressure', 0.2], ['Weight', 0.1]],
  HeartFailure: [['Weight', 0.5], ['HeartRate', 0.25], ['BloodPressure', 0.25]],
};
const outcomes: Record<string, [string, number][]> = {
  Urgent: [['ESCALATED-GP', 0.45], ['RESOLVED-VISIT', 0.3], ['RESOLVED-CALL', 0.25]],
  High: [['RESOLVED-CALL', 0.45], ['RESOLVED-VISIT', 0.25], ['ESCALATED-GP', 0.2], ['NO-ACTION-NEEDED', 0.1]],
  Medium: [['RESOLVED-CALL', 0.55], ['NO-ACTION-NEEDED', 0.25], ['RESOLVED-VISIT', 0.15], ['ESCALATED-GP', 0.05]],
  Low: [['RESOLVED-CALL', 0.45], ['NO-ACTION-NEEDED', 0.45], ['RESOLVED-VISIT', 0.1]],
};
const response: Record<string, [median: number, closedBeforeContact: number]> = { Urgent: [1.5, 0], High: [6, 0.03], Medium: [18, 0.08], Low: [40, 0.15] };

function mulberry32(seed: number) {
  return () => {
    seed = (seed + 0x6d2b79f5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const pick = (r: () => number, options: [string, number][]) => {
  let roll = r() * options.reduce((n, [, w]) => n + w, 0);
  for (const [value, w] of options) if ((roll -= w) <= 0) return value;
  return options[options.length - 1][0];
};
const logNormal = (r: () => number, median: number, sigma: number) => median * Math.exp(sigma * Math.sqrt(-2 * Math.log(1 - r())) * Math.cos(2 * Math.PI * r()));

type MockCase = { patient: number; ageHours: number; nodes: string[]; contactHours: number | null };
const cohort: MockCase[] = (() => {
  const r = mulberry32(20261209);
  const all: MockCase[] = [];
  for (let patient = 1; patient <= 1000; patient++) {
    const roll = r();
    const programme = roll < 0.04 ? null : roll < 0.48 ? 'Hypertension' : roll < 0.8 ? 'Diabetes' : 'HeartFailure';
    const tierRoll = r() + (programme === 'HeartFailure' ? 0.25 : 0);
    const tier = tierRoll < 0.5 ? 'Low' : tierRoll < 0.83 ? 'Medium' : 'High';
    if (!programme) continue;
    const count = 1 + (r() < 0.25 + 0.2 * ['Low', 'Medium', 'High'].indexOf(tier) ? 1 : 0) + (tier === 'High' && r() < 0.3 ? 1 : 0);
    const ages = Array.from({ length: count }, () => r() * 365 * 24).sort((a, b) => b - a);
    ages.forEach((ageHours, i) => {
      const latest = i === ages.length - 1;
      const kind = pick(r, kinds[programme]);
      const priority = priorityRules[tier][kind];
      const [median, early] = response[priority];
      const live = latest && (ageHours < 72 || (ageHours < 21 * 24 && r() < 0.5));
      let contact: string;
      let state: string;
      let contactHours: number | null = null;
      if (r() < early) {
        contact = 'ClosedBeforeContact';
        const resolved = logNormal(r, 20, 0.6);
        state = !live || resolved < ageHours ? 'Closed: alerts_resolved' : 'Open';
        if (state === 'Open') contact = 'AwaitingContact';
      } else {
        const h = logNormal(r, median, 0.9);
        if (h >= ageHours) { [contact, state] = live ? ['AwaitingContact', 'Open'] : ['ClosedBeforeContact', 'Closed: alerts_resolved']; } else {
          contactHours = h;
          contact = h <= 4 ? 'Within4Hours' : h <= 24 ? 'SameDay' : h <= 72 ? 'Within3Days' : 'Over3Days';
          state = live ? 'InProgress' : `Closed: ${pick(r, outcomes[priority])}`;
        }
      }
      const labels = [programme, tier, kind, priority, contact, state];
      all.push({ patient, ageHours, contactHours, nodes: labels.map((l, s) => `${stages[s]}:${l}`) });
    });
  }
  return all;
})();

export function journeySankey(days: number): JourneySankey {
  const inWindow = cohort.filter((c) => c.ageHours <= days * 24);
  const merged = new Map<string, JourneyPath>();
  for (const c of inWindow) {
    const key = c.nodes.join('|');
    const found = merged.get(key);
    if (found) found.count++;
    else merged.set(key, { nodes: c.nodes, count: 1 });
  }
  const paths = [...merged.values()].sort((a, b) => b.count - a.count || a.nodes.join('|').localeCompare(b.nodes.join('|')));
  const values = new Map<string, number>();
  for (const p of paths) for (const id of p.nodes) values.set(id, (values.get(id) ?? 0) + p.count);
  const order: JourneyNode[] = [...values].map(([id, value]) => ({ id, stage: id.slice(0, id.indexOf(':')) as JourneyStage, label: id.slice(id.indexOf(':') + 1), value }))
    .sort((a, b) => stages.indexOf(a.stage) - stages.indexOf(b.stage) || (rank[a.id] ?? 0) - (rank[b.id] ?? 0) || b.value - a.value || a.label.localeCompare(b.label));
  const { nodes, links } = flowFrom(paths, order);
  const contacts = inWindow.flatMap((c) => (c.contactHours === null ? [] : [c.contactHours])).sort((a, b) => a - b);
  const mid = contacts.length / 2;
  const median = contacts.length === 0 ? null : Math.round((contacts.length % 2 ? contacts[Math.floor(mid)] : (contacts[mid - 1] + contacts[mid]) / 2) * 10) / 10;
  return {
    generatedAt: day(0), window: { from: day(days), to: day(0) }, patients: new Set(inWindow.map((c) => c.patient)).size, cases: inWindow.length,
    medianHoursToFirstContact: median, stages, nodes, links, paths,
  };
}

const snomed = (code: string, display: string) => ({ system: 'http://snomed.info/sct', code, display });
const rxnorm = (code: string, display: string) => ({ system: 'http://www.nlm.nih.gov/research/umls/rxnorm', code, display });
const epicBp = (systolic: number, diastolic: number, effectiveAt: string) => ({ loinc: '85354-9', name: 'BloodPressure', value: null, systolic, diastolic, unit: 'mmHg', effectiveAt });
const vital = (loinc: string, name: string, value: number, unit: string, effectiveAt: string) => ({ loinc, name, value, systolic: null, diastolic: null, unit, effectiveAt });

export const epic: Record<string, EpicSummary> = {
  [RUTH]: { patientId: RUTH, epicPatientId: 'eSYN0001', syncedAt: day(2, 6), stale: true, summary: {
    conditions: [{ id: 'c1', code: snomed('84114007', 'Chronic heart failure (NYHA class II)'), clinicalStatus: 'active', onsetDate: '2021-02-10' }, { id: 'c2', code: snomed('49436004', 'Atrial fibrillation'), clinicalStatus: 'active', onsetDate: '2020-11-03' }],
    medications: [{ id: 'mr1', medication: rxnorm('855332', 'Warfarin 5 mg tablet'), status: 'active', authoredOn: '2026-09-10', dosage: 'once daily' }, { id: 'mr2', medication: rxnorm('313988', 'Furosemide 40 mg tablet'), status: 'active', authoredOn: '2026-09-10', dosage: 'once daily' }],
    vitals: [vital('29463-7', 'Weight', 71.0, 'kg', day(14)), epicBp(126, 80, day(14))],
    allergies: [{ id: 'a1', code: snomed('91936005', 'Penicillin'), clinicalStatus: 'active', criticality: 'low' }] } },
  [DANIEL]: { patientId: DANIEL, epicPatientId: 'eSYN0002', syncedAt: day(0, 7), stale: false, summary: {
    conditions: [{ id: 'c3', code: snomed('59621000', 'Essential hypertension'), clinicalStatus: 'active', onsetDate: '2019-06-18' }],
    medications: [{ id: 'mr3', medication: rxnorm('197361', 'Amlodipine 5 mg tablet'), status: 'active', authoredOn: '2026-10-01', dosage: 'once daily' }],
    vitals: [epicBp(144, 92, day(21))],
    allergies: [] } },
  [AMINA]: { patientId: AMINA, epicPatientId: 'eSYN0003', syncedAt: day(0, 7), stale: false, summary: {
    conditions: [{ id: 'c4', code: snomed('44054006', 'Type 2 diabetes mellitus'), clinicalStatus: 'active', onsetDate: '2023-01-09' }],
    medications: [{ id: 'mr4', medication: rxnorm('861007', 'Metformin 500 mg tablet'), status: 'active', authoredOn: '2026-10-01', dosage: 'twice daily' }],
    vitals: [vital('2339-0', 'Glucose', 7.8, 'mmol/L', day(40)), vital('8867-4', 'HeartRate', 72, '/min', day(40))],
    allergies: [] } },
};

// Reviews saved during a mock session; a POST adds one the way EHRbase would.
export const reviews: Record<string, StoredReview[]> = {
  [DANIEL]: [{ compositionUid: '6b1f0e52-3c1d-4a8e-9f42-1d2c3b4a5e6f::careloop::1', measuredAt: day(14, 10), systolic: 146, diastolic: 92 }],
};

type Handler = (m: RegExpMatchArray, url: URL, init?: RequestInit) => unknown | undefined;
const ok = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'content-type': 'application/json' } });
const notFound = () => new Response(JSON.stringify({ title: 'Not Found', status: 404 }), { status: 404, headers: { 'content-type': 'application/problem+json' } });

// One row per endpoint the app calls; the regex is the route, the handler returns the body or undefined for 404.
const routes: [RegExp, Handler][] = [
  [/\/care-record\/v1\/patients\/([^/]+)\/reviews\/blood-pressure$/, (m, _, init) => {
    if (init?.method !== 'POST') return reviews[m[1]] ?? (patients[m[1]] ? [] : undefined);
    const body = JSON.parse(String(init.body)) as { systolic: number; diastolic: number; measuredAt: string };
    const stored: StoredReview = { compositionUid: `${crypto.randomUUID()}::careloop::1`, ...body };
    reviews[m[1]] = [stored, ...(reviews[m[1]] ?? [])];
    return stored;
  }],
  [/\/care-record\/v1\/patients\/([^/]+)\/medicines$/, (m) => medicines[m[1]]],
  [/\/care-record\/v1\/patients\/([^/]+)$/, (m) => patients[m[1]]],
  [/\/readings\/v1\/patients\/([^/]+)\/readings$/, (m) => readings[m[1]]],
  [/\/readings\/v1\/patients\/([^/]+)\/alerts$/, (m) => alerts[m[1]]],
  [/\/care-coordination\/v1\/worklist$/, () => cases],
  [/\/care-coordination\/v1\/cases\/([^/]+)$/, (m) => cases.find((c) => c.id === m[1])],
  [/\/care-coordination\/v1\/journeys\/sankey$/, (_, url) => journeySankey(Number(url.searchParams.get('days') ?? 90))],
  [/\/epic-integration\/v1\/patients\/([^/]+)\/epic\/summary$/, (m) => epic[m[1]]],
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
        const body = handler(m, url, init);
        return body === undefined ? notFound() : ok(body);
      }
    }
    return real(input, init);
  };
}
