import { beforeEach, describe, expect, it } from 'vitest';
import { ProvenanceContract } from '../src/provenance';
import { FakeLedger, sha } from './fake';

const h = { model: sha('beat_ae.onnx'), dataset: sha('mitbih-ds1'), input: sha('recording-bytes'), output: sha('{"priority":"soon"}') };

describe('provenance', () => {
  let ledger: FakeLedger;
  const contract = new ProvenanceContract();
  beforeEach(() => (ledger = new FakeLedger()));
  const record = () => contract.Record(ledger.ctx('HospitalMSP'), 'result-0000001', 'biosignals', h.model, h.dataset, h.input, h.output);

  it('a recorded and approved result verifies against its output hash', async () => {
    await record();
    await contract.Approve(ledger.ctx('HospitalMSP'), 'result-0000001', sha('approval'), sha('vc-presentation'));
    expect(JSON.parse(await contract.Verify(ledger.ctx('PharmacyMSP'), 'result-0000001', h.output))).toEqual({ recorded: true, matches: true, approved: true });
  });

  it('EC-LED-003 a changed result no longer matches what was recorded', async () => {
    await record();
    const tampered = sha('{"priority":"routine"}');
    expect(JSON.parse(await contract.Verify(ledger.ctx('HospitalMSP'), 'result-0000001', tampered)).matches).toBe(false);
  });

  it('EC-LED-003 a stored record cannot be rewritten, and a result is approved once', async () => {
    await record();
    await expect(record()).rejects.toThrow('exists');
    await contract.Approve(ledger.ctx('HospitalMSP'), 'result-0000001', sha('approval'), sha('vc'));
    await expect(contract.Approve(ledger.ctx('HospitalMSP'), 'result-0000001', sha('approval-2'), sha('vc'))).rejects.toThrow('already-approved');
  });

  it('every value on the ledger is a hash, an id, a status or a time', async () => {
    await record();
    const stored = JSON.parse(ledger.publicText());
    expect(Object.keys(stored).sort()).toEqual(['datasetHash', 'inputHash', 'kind', 'modelHash', 'outputHash', 'recordedAt', 'recordedBy', 'resultId']);
  });
});
