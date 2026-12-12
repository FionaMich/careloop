import { beforeEach, describe, expect, it } from 'vitest';
import { ConsentContract } from '../src/consent';
import { FakeLedger, sha } from './fake';

const ruth = sha('salt-1:synthetic-patient-ruth');

describe('consent', () => {
  let ledger: FakeLedger;
  const contract = new ConsentContract();
  beforeEach(() => (ledger = new FakeLedger()));

  it('EC-LED-001 no record means no consent', async () => {
    expect(await contract.IsAllowed(ledger.ctx('HospitalMSP'), ruth, 'referral', 'SpecialistClinicMSP')).toBe(false);
  });

  it('EC-LED-002 data stops the moment consent is revoked', async () => {
    await contract.Grant(ledger.ctx('HospitalMSP'), ruth, 'referral', 'SpecialistClinicMSP');
    expect(await contract.IsAllowed(ledger.ctx('SpecialistClinicMSP'), ruth, 'referral', 'SpecialistClinicMSP')).toBe(true);
    await contract.Revoke(ledger.ctx('HospitalMSP'), ruth, 'referral', 'SpecialistClinicMSP');
    expect(await contract.IsAllowed(ledger.ctx('SpecialistClinicMSP'), ruth, 'referral', 'SpecialistClinicMSP')).toBe(false);
  });

  it('consent is per purpose and per recipient', async () => {
    await contract.Grant(ledger.ctx('HospitalMSP'), ruth, 'referral', 'SpecialistClinicMSP');
    expect(await contract.IsAllowed(ledger.ctx('HospitalMSP'), ruth, 'research', 'SpecialistClinicMSP')).toBe(false);
    expect(await contract.IsAllowed(ledger.ctx('HospitalMSP'), ruth, 'referral', 'PharmacyMSP')).toBe(false);
  });

  it('EC-LED-004 only the custodian organisation may revoke', async () => {
    await contract.Grant(ledger.ctx('HospitalMSP'), ruth, 'dispensing', 'PharmacyMSP');
    await expect(contract.Revoke(ledger.ctx('PharmacyMSP'), ruth, 'dispensing', 'PharmacyMSP')).rejects.toThrow('not-custodian');
    await expect(contract.Grant(ledger.ctx('SpecialistClinicMSP'), ruth, 'dispensing', 'PharmacyMSP')).rejects.toThrow('not-custodian');
  });

  it('EC-LED-005 a replayed grant changes nothing and emits nothing', async () => {
    await contract.Grant(ledger.ctx('HospitalMSP'), ruth, 'treatment', 'ImagingCentreMSP');
    const before = ledger.publicText();
    await contract.Grant(ledger.ctx('HospitalMSP'), ruth, 'treatment', 'ImagingCentreMSP');
    expect(ledger.publicText()).toBe(before);
    expect(ledger.events).toHaveLength(1);
  });

  it('EC-LED-006 refuses anything but a salted hash as the patient reference', async () => {
    await expect(contract.Grant(ledger.ctx('HospitalMSP'), 'synthetic-patient-ruth', 'referral', 'PharmacyMSP')).rejects.toThrow('invalid-hash');
    await expect(contract.Grant(ledger.ctx('HospitalMSP'), ruth, 'referral', 'UnknownMSP')).rejects.toThrow('unknown-org');
    await expect(contract.Grant(ledger.ctx('UnknownMSP'), ruth, 'referral', 'PharmacyMSP')).rejects.toThrow('unknown-org');
  });

  it('a revoked consent can be granted again with a new version', async () => {
    await contract.Grant(ledger.ctx('HospitalMSP'), ruth, 'referral', 'SpecialistClinicMSP');
    await contract.Revoke(ledger.ctx('HospitalMSP'), ruth, 'referral', 'SpecialistClinicMSP');
    const again = JSON.parse(await contract.Grant(ledger.ctx('HospitalMSP'), ruth, 'referral', 'SpecialistClinicMSP'));
    expect(again).toMatchObject({ status: 'granted', version: 3 });
  });
});
