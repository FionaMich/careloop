import { Context, Contract, Info, Transaction } from 'fabric-contract-api';
import { LedgerError, Org, caller, hash, id, oneOf, read, txTime, write } from './ledger';

export const KINDS = ['imaging', 'biosignals'] as const;

export interface Provenance {
  resultId: string;
  kind: (typeof KINDS)[number];
  modelHash: string;
  datasetHash: string;
  inputHash: string;
  outputHash: string;
  recordedBy: Org;
  recordedAt: string;
  approval?: { approvalHash: string; clinicianRef: string; approvedBy: Org; approvedAt: string };
}

/**
 * AI result provenance for the Imaging and Biosignals Labs: which model and dataset produced which output from which
 * input, and which clinician approved it. Written once; a second write for the same result is refused, so changing a
 * stored result is visible as a hash mismatch on the verification page (EC-LED-003).
 */
@Info({ title: 'ProvenanceContract', description: 'Model, dataset, input and output hashes with clinician approval' })
export class ProvenanceContract extends Contract {
  constructor() {
    super('provenance');
  }

  @Transaction()
  public async Record(
    ctx: Context, resultId: string, kind: string, modelHash: string, datasetHash: string, inputHash: string, outputHash: string,
  ): Promise<string> {
    const rid = id(resultId, 'resultId');
    if (await read<Provenance>(ctx, key(ctx, rid))) {
      throw new LedgerError('exists', 'provenance for this result is already recorded and cannot be rewritten');
    }
    const record: Provenance = {
      resultId: rid, kind: oneOf(kind, KINDS, 'kind'), modelHash: hash(modelHash, 'modelHash'), datasetHash: hash(datasetHash, 'datasetHash'),
      inputHash: hash(inputHash, 'inputHash'), outputHash: hash(outputHash, 'outputHash'), recordedBy: caller(ctx), recordedAt: txTime(ctx),
    };
    await write(ctx, key(ctx, rid), record);
    return JSON.stringify(record);
  }

  /**
   * The clinician reference is the hash of their Entra Verified ID credential presentation; ledger-gateway checks the
   * credential before it submits, so an unverified clinician never reaches this call (section 19).
   */
  @Transaction()
  public async Approve(ctx: Context, resultId: string, approvalHash: string, clinicianRef: string): Promise<string> {
    const record = await this.require(ctx, resultId);
    if (record.approval) {
      throw new LedgerError('already-approved', 'a result is approved once');
    }
    const approved: Provenance = {
      ...record,
      approval: { approvalHash: hash(approvalHash, 'approvalHash'), clinicianRef: hash(clinicianRef, 'clinicianRef'), approvedBy: caller(ctx), approvedAt: txTime(ctx) },
    };
    await write(ctx, key(ctx, record.resultId), approved);
    return JSON.stringify(approved);
  }

  /** Recompute the output hash off-chain and ask: does it still match what was recorded? */
  @Transaction(false)
  public async Verify(ctx: Context, resultId: string, outputHash: string): Promise<string> {
    const record = await read<Provenance>(ctx, key(ctx, id(resultId, 'resultId')));
    const given = hash(outputHash, 'outputHash');
    return JSON.stringify({ recorded: Boolean(record), matches: record?.outputHash === given, approved: Boolean(record?.approval) });
  }

  @Transaction(false)
  public async Get(ctx: Context, resultId: string): Promise<string> {
    return JSON.stringify(await this.require(ctx, resultId));
  }

  private async require(ctx: Context, resultId: string): Promise<Provenance> {
    const record = await read<Provenance>(ctx, key(ctx, id(resultId, 'resultId')));
    if (!record) {
      throw new LedgerError('not-found', 'no provenance for this result');
    }
    return record;
  }
}

function key(ctx: Context, resultId: string): string {
  return ctx.stub.createCompositeKey('provenance', [resultId]);
}
