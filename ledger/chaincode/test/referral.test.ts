import { beforeEach, describe, expect, it } from 'vitest';
import { ReferralContract, collectionFor } from '../src/referral';
import { FakeLedger, sha } from './fake';

const patient = sha('salt-2:synthetic-patient-daniel');
const pointer = sha('careloop://care-coordination/referrals/synthetic-0001');

describe('referral', () => {
  let ledger: FakeLedger;
  const contract = new ReferralContract();
  beforeEach(() => (ledger = new FakeLedger()));
  const send = () => contract.Send(ledger.ctx('HospitalMSP', { pointer }), 'ref-00000001', patient, 'SpecialistClinicMSP');

  it('moves through sent, accepted, seen and closed, each by the side allowed to', async () => {
    await send();
    await contract.Move(ledger.ctx('SpecialistClinicMSP'), 'ref-00000001', 'accepted');
    await contract.Move(ledger.ctx('SpecialistClinicMSP'), 'ref-00000001', 'seen');
    const closed = JSON.parse(await contract.Move(ledger.ctx('HospitalMSP'), 'ref-00000001', 'closed'));
    expect(closed.history.map((h: { state: string }) => h.state)).toEqual(['sent', 'accepted', 'seen', 'closed']);
    expect(ledger.events.map((e) => (e.payload as { state: string }).state)).toEqual(['sent', 'accepted', 'seen', 'closed']);
  });

  it('EC-LED-007 the sender cannot accept its own referral and a third organisation cannot touch it', async () => {
    await send();
    await expect(contract.Move(ledger.ctx('HospitalMSP'), 'ref-00000001', 'accepted')).rejects.toThrow('not-party');
    await expect(contract.Move(ledger.ctx('PharmacyMSP'), 'ref-00000001', 'closed')).rejects.toThrow('not-party');
  });

  it('EC-LED-008 skipping or reversing a state is refused', async () => {
    await send();
    await expect(contract.Move(ledger.ctx('SpecialistClinicMSP'), 'ref-00000001', 'seen')).rejects.toThrow('invalid-transition');
    await contract.Move(ledger.ctx('HospitalMSP'), 'ref-00000001', 'closed');
    await expect(contract.Move(ledger.ctx('SpecialistClinicMSP'), 'ref-00000001', 'accepted')).rejects.toThrow('invalid-transition');
  });

  it('EC-LED-005 a replayed Send is refused', async () => {
    await send();
    await expect(send()).rejects.toThrow('exists');
  });

  it('the pointer lives only in the two organisations’ private collection, never in public state or events', async () => {
    await send();
    expect(ledger.publicText()).not.toContain(pointer);
    expect(JSON.stringify(ledger.events)).not.toContain(pointer);
    expect(ledger.collections.get(collectionFor('HospitalMSP', 'SpecialistClinicMSP'))?.size).toBe(1);
    expect(await contract.Pointer(ledger.ctx('SpecialistClinicMSP'), 'ref-00000001')).toBe(pointer);
    await expect(contract.Pointer(ledger.ctx('PharmacyMSP'), 'ref-00000001')).rejects.toThrow('not-found');
  });

  it('a Send without the pointer in the transient map is refused', async () => {
    await expect(contract.Send(ledger.ctx('HospitalMSP'), 'ref-00000002', patient, 'PharmacyMSP')).rejects.toThrow('missing-pointer');
  });
});
