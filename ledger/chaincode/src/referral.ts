import { Context, Contract, Info, Transaction } from 'fabric-contract-api';
import { LedgerError, Org, caller, emit, hash, id, org, read, txTime, write } from './ledger';

export type ReferralState = 'sent' | 'accepted' | 'seen' | 'closed';

export interface Referral {
  referralId: string;
  patientRef: string;
  from: Org;
  to: Org;
  state: ReferralState;
  history: { state: ReferralState; by: Org; at: string }[];
}

/** Which organisation may move a referral from one state to the next. Anything not listed is refused. */
const TRANSITIONS: Record<ReferralState, Partial<Record<ReferralState, 'from' | 'to' | 'either'>>> = {
  sent: { accepted: 'to', closed: 'from' },
  accepted: { seen: 'to', closed: 'either' },
  seen: { closed: 'either' },
  closed: {},
};

/**
 * The private data collection for a pair of organisations, named in the same order both sides compute. Defined in
 * collections_config.json; only the two members hold the referral pointer (the off-chain record's location hash).
 */
export function collectionFor(a: Org, b: Org): string {
  const [x, y] = [a, b].sort();
  return `referral-${x}-${y}`;
}

/**
 * Referral handoff between two organisations: sent, accepted, seen, closed. The endorsement policy requires both
 * organisations; the chaincode additionally checks that the submitter is the side allowed to make each move.
 */
@Info({ title: 'ReferralContract', description: 'Referral state machine between two care organisations' })
export class ReferralContract extends Contract {
  constructor() {
    super('referral');
  }

  /** The pointer arrives in the transient map, so it never appears in the transaction proposal written to blocks. */
  @Transaction()
  public async Send(ctx: Context, referralId: string, patientRef: string, to: string): Promise<string> {
    const rid = id(referralId, 'referralId');
    const target = org(to, 'to');
    const from = caller(ctx);
    if (target === from) {
      throw new LedgerError('self-referral', 'a referral must go to another organisation');
    }
    if (await read<Referral>(ctx, key(ctx, rid))) {
      throw new LedgerError('exists', 'referral id already used'); // replay of a Send is refused (EC-LED-005)
    }
    const pointer = ctx.stub.getTransient().get('pointer');
    if (!pointer) {
      throw new LedgerError('missing-pointer', 'the referral pointer must be sent in the transient field "pointer"');
    }
    hash(Buffer.from(pointer).toString('utf8'), 'pointer');
    const at = txTime(ctx);
    const referral: Referral = { referralId: rid, patientRef: hash(patientRef, 'patientRef'), from, to: target, state: 'sent', history: [{ state: 'sent', by: from, at }] };
    await write(ctx, key(ctx, rid), referral);
    await ctx.stub.putPrivateData(collectionFor(from, target), key(ctx, rid), pointer);
    emit(ctx, 'ReferralStateChanged', { referralId: rid, state: 'sent', from, to: target });
    return JSON.stringify(referral);
  }

  @Transaction()
  public async Move(ctx: Context, referralId: string, next: string): Promise<string> {
    const referral = await this.require(ctx, referralId);
    const by = caller(ctx);
    const who = TRANSITIONS[referral.state][next as ReferralState];
    if (!who) {
      throw new LedgerError('invalid-transition', `a ${referral.state} referral cannot become ${next}`);
    }
    const allowed = who === 'either' ? [referral.from, referral.to] : [referral[who]];
    if (!allowed.includes(by)) {
      throw new LedgerError('not-party', `${by} may not move this referral to ${next}`);
    }
    const state = next as ReferralState;
    const moved: Referral = { ...referral, state, history: [...referral.history, { state, by, at: txTime(ctx) }] };
    await write(ctx, key(ctx, referral.referralId), moved);
    emit(ctx, 'ReferralStateChanged', { referralId: referral.referralId, state, from: referral.from, to: referral.to });
    return JSON.stringify(moved);
  }

  @Transaction(false)
  public async Get(ctx: Context, referralId: string): Promise<string> {
    return JSON.stringify(await this.require(ctx, referralId));
  }

  /** Only the two parties hold the collection, so anyone else gets an error from their own peer. */
  @Transaction(false)
  public async Pointer(ctx: Context, referralId: string): Promise<string> {
    const referral = await this.require(ctx, referralId);
    const bytes = await ctx.stub.getPrivateData(collectionFor(referral.from, referral.to), key(ctx, referral.referralId));
    if (!bytes || bytes.length === 0) {
      throw new LedgerError('not-found', 'no pointer visible to this organisation');
    }
    return Buffer.from(bytes).toString('utf8');
  }

  private async require(ctx: Context, referralId: string): Promise<Referral> {
    const referral = await read<Referral>(ctx, key(ctx, id(referralId, 'referralId')));
    if (!referral) {
      throw new LedgerError('not-found', 'no such referral');
    }
    return referral;
  }
}

function key(ctx: Context, referralId: string): string {
  return ctx.stub.createCompositeKey('referral', [referralId]);
}
