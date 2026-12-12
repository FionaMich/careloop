import { Context } from 'fabric-contract-api';

/**
 * Shared rules for every CareLoop contract. The ledger holds salted hashes, opaque identifiers and status only:
 * never a name, date of birth, record number or clinical text (AGENTS.md section 8). Erasure works by deleting the
 * off-chain record and its salt, after which the hash on the ledger points at nothing.
 */

export const ORGS = ['HospitalMSP', 'SpecialistClinicMSP', 'ImagingCentreMSP', 'PharmacyMSP'] as const;
export type Org = (typeof ORGS)[number];

const HASH = /^[a-f0-9]{64}$/;
const ID = /^[A-Za-z0-9-]{8,64}$/;

export class LedgerError extends Error {
  constructor(public readonly code: string, message: string) {
    super(`${code}: ${message}`);
  }
}

/** A SHA-256 hex digest computed off-chain with a per-patient salt; anything else is refused. */
export function hash(value: unknown, field: string): string {
  if (typeof value !== 'string' || !HASH.test(value)) {
    throw new LedgerError('invalid-hash', `${field} must be a 64-character lower-case SHA-256 hex digest`);
  }
  return value;
}

export function id(value: unknown, field: string): string {
  if (typeof value !== 'string' || !ID.test(value)) {
    throw new LedgerError('invalid-id', `${field} must be 8 to 64 letters, digits or hyphens`);
  }
  return value;
}

export function org(value: unknown, field: string): Org {
  if (typeof value !== 'string' || !(ORGS as readonly string[]).includes(value)) {
    throw new LedgerError('unknown-org', `${field} must be one of ${ORGS.join(', ')}`);
  }
  return value as Org;
}

export function oneOf<T extends string>(value: unknown, allowed: readonly T[], field: string): T {
  if (typeof value !== 'string' || !(allowed as readonly string[]).includes(value)) {
    throw new LedgerError('invalid-value', `${field} must be one of ${allowed.join(', ')}`);
  }
  return value as T;
}

/** The submitting organisation, from its Fabric CA certificate: never from an argument. */
export function caller(ctx: Context): Org {
  return org(ctx.clientIdentity.getMSPID(), 'caller');
}

/** Transaction time agreed by every endorser, so all peers write the same value (never the local clock). */
export function txTime(ctx: Context): string {
  const ts = ctx.stub.getTxTimestamp();
  const millis = Number(ts.seconds.toString()) * 1000 + Math.floor(ts.nanos / 1e6);
  return new Date(millis).toISOString();
}

export async function read<T>(ctx: Context, key: string): Promise<T | undefined> {
  const bytes = await ctx.stub.getState(key);
  return bytes && bytes.length > 0 ? (JSON.parse(Buffer.from(bytes).toString('utf8')) as T) : undefined;
}

/** Keys sorted so every endorser serialises the same bytes, or endorsements would not match. */
export async function write(ctx: Context, key: string, value: object): Promise<void> {
  await ctx.stub.putState(key, Buffer.from(stableJson(value)));
}

export function stableJson(value: unknown): string {
  return JSON.stringify(value, (_k, v) =>
    v && typeof v === 'object' && !Array.isArray(v) ? Object.fromEntries(Object.entries(v).sort(([a], [b]) => a.localeCompare(b))) : v,
  );
}

/** Events carry ids and states only; the Service Bus bridge forwards them to the worklist. */
export function emit(ctx: Context, name: string, payload: object): void {
  ctx.stub.setEvent(name, Buffer.from(stableJson(payload)));
}
