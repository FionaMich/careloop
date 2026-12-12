import { ConsentContract } from './consent';
import { ProvenanceContract } from './provenance';
import { ReferralContract } from './referral';

export { ConsentContract, ProvenanceContract, ReferralContract };
export const contracts: (typeof ConsentContract | typeof ReferralContract | typeof ProvenanceContract)[] = [ConsentContract, ReferralContract, ProvenanceContract];
