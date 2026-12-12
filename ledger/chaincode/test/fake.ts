import { createHash } from 'node:crypto';
import { Context } from 'fabric-contract-api';

/**
 * An in-memory world state standing in for a peer: public state, private collections with membership, events and the
 * agreed transaction time. Enough to test every contract rule without a Fabric network (ADR 0018).
 */
export class FakeLedger {
  readonly state = new Map<string, Buffer>();
  readonly collections = new Map<string, Map<string, Buffer>>();
  readonly events: { name: string; payload: unknown }[] = [];
  now = Date.parse('2026-12-12T09:00:00Z');

  ctx(msp: string, transient: Record<string, string> = {}): Context {
    const ledger = this;
    const stub = {
      getState: async (k: string) => ledger.state.get(k) ?? Buffer.alloc(0),
      putState: async (k: string, v: Uint8Array) => void ledger.state.set(k, Buffer.from(v)),
      createCompositeKey: (type: string, parts: string[]) => `\u0000${type}\u0000${parts.join('\u0000')}\u0000`,
      getTxTimestamp: () => ({ seconds: { toString: () => String(Math.floor(ledger.now / 1000)) }, nanos: (ledger.now % 1000) * 1e6 }),
      setEvent: (name: string, payload: Uint8Array) => void ledger.events.push({ name, payload: JSON.parse(Buffer.from(payload).toString()) }),
      getTransient: () => new Map(Object.entries(transient).map(([k, v]) => [k, Buffer.from(v)])),
      putPrivateData: async (c: string, k: string, v: Uint8Array) => {
        ledger.assertMember(c, msp);
        ledger.collection(c).set(k, Buffer.from(v));
      },
      getPrivateData: async (c: string, k: string) => {
        if (!c.split('-').includes(msp)) return Buffer.alloc(0); // a non-member peer holds no copy of the collection
        return ledger.collection(c).get(k) ?? Buffer.alloc(0);
      },
    };
    return { stub, clientIdentity: { getMSPID: () => msp } } as unknown as Context;
  }

  /** Every value written to public state, as text: what a block reader would see. */
  publicText(): string {
    return [...this.state.values()].map((v) => v.toString('utf8')).join('\n');
  }

  private collection(name: string): Map<string, Buffer> {
    if (!this.collections.has(name)) this.collections.set(name, new Map());
    return this.collections.get(name)!;
  }

  private assertMember(collection: string, msp: string): void {
    if (!collection.split('-').includes(msp)) throw new Error(`${msp} is not a member of ${collection}`);
  }
}

export const sha = (s: string) => createHash('sha256').update(s).digest('hex');
