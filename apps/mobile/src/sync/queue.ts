/**
 * Outbox: every write is stored here first and posted when online. The item id is the record's own id, which
 * the API treats as the idempotency key (a replayed POST gets 200, not a second row), so a retry never
 * records twice. Items go out oldest first and the queue stops at the first network failure to keep order.
 */
export interface OutboxItem {
  id: string;
  path: string;
  body: string;
  attempts: number;
  createdAt: string;
}

export interface OutboxStore {
  all(): Promise<OutboxItem[]>;
  /** Upsert by id: enqueueing the same record twice leaves one item. */
  put(item: OutboxItem): Promise<void>;
  remove(id: string): Promise<void>;
  bump(id: string): Promise<void>;
}

export type Fetch = (url: string, init: { method: 'POST'; headers: Record<string, string>; body: string }) => Promise<{ status: number }>;

export interface FlushResult {
  sent: string[];
  /** 4xx other than 408 and 429: the server will never accept it, so it is dropped rather than retried forever. */
  rejected: string[];
  /** Still queued after a network error or 5xx. */
  pending: string[];
}

export async function enqueue(store: OutboxStore, id: string, path: string, body: unknown, now = new Date()): Promise<void> {
  await store.put({ id, path, body: JSON.stringify(body), attempts: 0, createdAt: now.toISOString() });
}

export async function flush(store: OutboxStore, fetch: Fetch, baseUrl: string): Promise<FlushResult> {
  const result: FlushResult = { sent: [], rejected: [], pending: [] };
  const items = (await store.all()).sort((a, b) => a.createdAt.localeCompare(b.createdAt));
  for (let i = 0; i < items.length; i++) {
    const item = items[i];
    let status: number;
    try {
      ({ status } = await fetch(baseUrl + item.path, { method: 'POST', headers: { 'content-type': 'application/json' }, body: item.body }));
    } catch {
      status = 0;
    }
    if (status >= 200 && status < 300) {
      await store.remove(item.id);
      result.sent.push(item.id);
    } else if (status >= 400 && status < 500 && status !== 408 && status !== 429) {
      await store.remove(item.id);
      result.rejected.push(item.id);
    } else {
      await store.bump(item.id);
      result.pending.push(...items.slice(i).map((x) => x.id));
      break;
    }
  }
  return result;
}

export class MemoryOutbox implements OutboxStore {
  private items = new Map<string, OutboxItem>();
  async all() {
    return [...this.items.values()];
  }
  async put(item: OutboxItem) {
    this.items.set(item.id, item);
  }
  async remove(id: string) {
    this.items.delete(id);
  }
  async bump(id: string) {
    const item = this.items.get(id);
    if (item) item.attempts += 1;
  }
}
