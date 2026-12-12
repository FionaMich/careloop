import { Context, Contract, Info, Transaction } from 'fabric-contract-api';
import { LedgerError, Org, caller, emit, hash, oneOf, org, read, txTime, write } from './ledger';

export const PURPOSES = ['treatment', 'referral', 'imaging-review', 'dispensing', 'research'] as const;
export type Purpose = (typeof PURPOSES)[number];

export interface Consent {
  patientRef: string; // salted SHA-256 of the CareLoop patient id; the salt never leaves ledger-gateway
  purpose: Purpose;
  recipient: Org;
  custodian: Org; // the patient's care organisation, the only one that may grant or revoke
  status: 'granted' | 'revoked';
  grantedAt: string;
  revokedAt?: string;
  version: number;
}

export function consentKey(ctx: Context, patientRef: string, purpose: string, recipient: string): string {
  return ctx.stub.createCompositeKey('consent', [patientRef, purpose, recipient]);
}

/**
 * Consent per patient, purpose and recipient organisation. Every service asks `IsAllowed` through ledger-gateway before
 * data moves; a revoked consent stops the next check, not just future grants (EC-LED-002).
 */
@Info({ title: 'ConsentContract', description: 'Grant, revoke and check consent per purpose and recipient' })
export class ConsentContract extends Contract {
  constructor() {
    super('consent');
  }

  @Transaction()
  public async Grant(ctx: Context, patientRef: string, purpose: string, recipient: string): Promise<string> {
    const ref = hash(patientRef, 'patientRef');
    const p = oneOf(purpose, PURPOSES, 'purpose');
    const to = org(recipient, 'recipient');
    const by = caller(ctx);
    if (to === by) {
      throw new LedgerError('self-consent', 'an organisation does not need consent to read its own records');
    }
    const key = consentKey(ctx, ref, p, to);
    const existing = await read<Consent>(ctx, key);
    if (existing && existing.custodian !== by) {
      throw new LedgerError('not-custodian', 'only the organisation that first recorded this consent may change it');
    }
    if (existing?.status === 'granted') {
      return JSON.stringify(existing); // a replayed grant changes nothing (EC-LED-005)
    }
    const consent: Consent = {
      patientRef: ref, purpose: p, recipient: to, custodian: by, status: 'granted', grantedAt: txTime(ctx), version: (existing?.version ?? 0) + 1,
    };
    await write(ctx, key, consent);
    emit(ctx, 'ConsentChanged', { purpose: p, recipient: to, status: consent.status, version: consent.version });
    return JSON.stringify(consent);
  }

  @Transaction()
  public async Revoke(ctx: Context, patientRef: string, purpose: string, recipient: string): Promise<string> {
    const key = consentKey(ctx, hash(patientRef, 'patientRef'), oneOf(purpose, PURPOSES, 'purpose'), org(recipient, 'recipient'));
    const existing = await read<Consent>(ctx, key);
    if (!existing) {
      throw new LedgerError('not-found', 'no consent recorded for this purpose and recipient');
    }
    if (existing.custodian !== caller(ctx)) {
      throw new LedgerError('not-custodian', 'only the custodian organisation may revoke');
    }
    if (existing.status === 'revoked') {
      return JSON.stringify(existing);
    }
    const revoked: Consent = { ...existing, status: 'revoked', revokedAt: txTime(ctx), version: existing.version + 1 };
    await write(ctx, key, revoked);
    emit(ctx, 'ConsentChanged', { purpose: revoked.purpose, recipient: revoked.recipient, status: revoked.status, version: revoked.version });
    return JSON.stringify(revoked);
  }

  /** True only for a consent that exists and is granted: no record means no (EC-LED-001). */
  @Transaction(false)
  public async IsAllowed(ctx: Context, patientRef: string, purpose: string, recipient: string): Promise<boolean> {
    const consent = await read<Consent>(ctx, consentKey(ctx, hash(patientRef, 'patientRef'), oneOf(purpose, PURPOSES, 'purpose'), org(recipient, 'recipient')));
    return consent?.status === 'granted';
  }
}
