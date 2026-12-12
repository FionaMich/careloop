// k6 load test for the imaging path: chest films arriving at POST /v1/studies, then polling for the result.
// Run against a local stack: k6 run -e BASE_URL=http://localhost:8086 services/imaging/load/upload.js
// Synthetic images only: a generated PNG per virtual user, random care teams and patient ids, never a seeded persona.
import http from 'k6/http';
import { check, sleep } from 'k6';
import { uuidv4 } from 'https://jslib.k6.io/k6-utils/1.4.0/index.js';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:8086';
const IMAGE = open(__ENV.IMAGE || './sample-chest.pgm', 'b');
const TEAMS = Array.from({ length: 8 }, (_, i) => `team-load-${i}`);

export const options = {
  scenarios: {
    upload: {
      executor: 'ramping-arrival-rate',
      startRate: 1,
      timeUnit: '1s',
      preAllocatedVUs: 10,
      maxVUs: 60,
      stages: [
        { target: 5, duration: '1m' },
        { target: 15, duration: '2m' },
        { target: 0, duration: '30s' },
      ],
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    'http_req_duration{name:upload}': ['p(95)<800'],
    'result_wait_seconds': ['p(95)<60'],
  },
};

import { Trend } from 'k6/metrics';
const waited = new Trend('result_wait_seconds');

export default function () {
  const team = TEAMS[Math.floor(Math.random() * TEAMS.length)];
  const headers = { 'X-CareLoop-Staff-Id': `staff-${__VU}`, 'X-CareLoop-Care-Team': team, 'X-CareLoop-Patient-Id': uuidv4() };
  // The service dedupes by a hash of the pixels (EC-IMG-004), so each upload rewrites the last eight pixels of an
  // uncompressed PGM; a PNG would need its CRC and zlib checksum rebuilt.
  const pixels = new Uint8Array(IMAGE.slice(0));
  const stamp = new DataView(pixels.buffer, pixels.length - 8);
  stamp.setUint32(0, Math.floor(Math.random() * 2 ** 32));
  stamp.setUint32(4, __VU * 100000 + __ITER);
  const body = { file: http.file(pixels.buffer, `${uuidv4()}.pgm`, 'image/x-portable-graymap') };
  const up = http.post(`${BASE_URL}/v1/studies`, body, { headers, tags: { name: 'upload' } });
  if (!check(up, { 'accepted': (r) => r.status === 202 })) return;
  const id = up.json('id');
  const t0 = Date.now();
  for (let i = 0; i < 60; i++) {
    sleep(1);
    const r = http.get(`${BASE_URL}/v1/studies/${id}`, { headers, tags: { name: 'poll' } });
    const status = r.json('status');
    if (status && status !== 'pending') {
      waited.add((Date.now() - t0) / 1000);
      check(r, { 'completed or gated': () => status === 'complete' || status === 'unsuitable' });
      return;
    }
  }
  waited.add(60);
}
