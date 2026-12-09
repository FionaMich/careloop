// k6 load test for the busiest path: home and device readings arriving at POST /v1/readings.
// Run against a local stack or a demo cluster: k6 run -e BASE_URL=http://localhost:8080 services/readings/load/ingest.js
// Synthetic patients only: random ids, never a seeded persona.
import http from 'k6/http';
import { check } from 'k6';
import { uuidv4 } from 'https://jslib.k6.io/k6-utils/1.4.0/index.js';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:8080';
const PATIENTS = Array.from({ length: 500 }, () => uuidv4());

export const options = {
  scenarios: {
    ingest: {
      executor: 'ramping-arrival-rate',
      startRate: 20,
      timeUnit: '1s',
      preAllocatedVUs: 50,
      maxVUs: 300,
      stages: [
        { target: 100, duration: '1m' },
        { target: 300, duration: '3m' },
        { target: 0, duration: '30s' },
      ],
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<300'],
  },
};

function reading() {
  const patientId = PATIENTS[Math.floor(Math.random() * PATIENTS.length)];
  const recordedAt = new Date(Date.now() - 60_000).toISOString();
  if (Math.random() < 0.6) {
    return { id: uuidv4(), patientId, kind: 'BloodPressure', systolic: 110 + Math.floor(Math.random() * 50), diastolic: 70 + Math.floor(Math.random() * 30), recordedAt, source: 'Device' };
  }
  return { id: uuidv4(), patientId, kind: 'Glucose', value: Math.round((4 + Math.random() * 8) * 10) / 10, recordedAt, source: 'Home' };
}

export default function () {
  const response = http.post(`${BASE_URL}/v1/readings`, JSON.stringify(reading()), { headers: { 'Content-Type': 'application/json' } });
  check(response, { 'reading stored': (r) => r.status === 201 });
}
