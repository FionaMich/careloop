import { API_URL, PATHS, api } from '../api/client';
import type { Db } from '../db';
import type { LocalReading, RecordReadingRequest } from '../domain/types';
import { applyServerCarePlan, mergeReadings } from './conflicts';
import { enqueue, flush } from './queue';

/** Local first: the reading is on the device and in the outbox before any network call. */
export async function recordReading(db: Db, reading: RecordReadingRequest): Promise<void> {
  const local: LocalReading = { ...reading, syncedAt: null };
  await db.readings.upsertMany([local]);
  await enqueue(db.outbox, reading.id, PATHS.recordReading, reading);
}

export interface SyncOutcome {
  online: boolean;
  pending: number;
}

/** Push the outbox, then pull what the server holds. Any network failure means offline; local data stays authoritative until next time. */
export async function sync(db: Db, patientId: string): Promise<SyncOutcome> {
  const flushed = await flush(db.outbox, fetch, API_URL);
  try {
    const [serverReadings, medicines] = await Promise.all([api.readings(patientId), api.medicines(patientId)]);
    const local = await db.readings.list(patientId);
    await db.readings.upsertMany(mergeReadings(local, serverReadings));
    await db.carePlan.replaceMedicines(patientId, applyServerCarePlan(await db.carePlan.medicines(patientId), medicines));
    return { online: true, pending: flushed.pending.length };
  } catch {
    return { online: false, pending: flushed.pending.length };
  }
}
