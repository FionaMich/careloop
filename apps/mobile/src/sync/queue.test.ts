import { MemoryOutbox, enqueue, flush, type Fetch } from './queue';

const offline: Fetch = async () => {
  throw new TypeError('Network request failed');
};

function server(statuses: number[] = []) {
  const calls: { url: string; body: string }[] = [];
  const fetch: Fetch = async (url, init) => {
    calls.push({ url, body: init.body });
    return { status: statuses.shift() ?? 201 };
  };
  return { fetch, calls };
}

describe('outbox', () => {
  test('an item enqueued offline stays queued and is sent once online', async () => {
    const store = new MemoryOutbox();
    await enqueue(store, 'r1', '/readings/v1/readings', { id: 'r1', value: 7 });

    expect(await flush(store, offline, 'http://api')).toEqual({ sent: [], rejected: [], pending: ['r1'] });
    expect((await store.all())[0].attempts).toBe(1);

    const api = server();
    expect(await flush(store, api.fetch, 'http://api')).toEqual({ sent: ['r1'], rejected: [], pending: [] });
    expect(api.calls).toEqual([{ url: 'http://api/readings/v1/readings', body: '{"id":"r1","value":7}' }]);
    expect(await store.all()).toEqual([]);
  });

  test('a retry after a lost response resends the same id, so the server deduplicates (200, not a second row)', async () => {
    const store = new MemoryOutbox();
    await enqueue(store, 'r1', '/p', { id: 'r1' });
    await flush(store, async () => ({ status: 503 }), 'http://api');
    const api = server([200]);
    const result = await flush(store, api.fetch, 'http://api');
    expect(result.sent).toEqual(['r1']);
    expect(api.calls[0].body).toBe('{"id":"r1"}');
  });

  test('enqueueing the same record twice leaves one item', async () => {
    const store = new MemoryOutbox();
    await enqueue(store, 'r1', '/p', { id: 'r1', v: 1 });
    await enqueue(store, 'r1', '/p', { id: 'r1', v: 1 });
    expect(await store.all()).toHaveLength(1);
  });

  test('sends oldest first and stops at the first network failure to keep order', async () => {
    const store = new MemoryOutbox();
    await enqueue(store, 'b', '/p', {}, new Date('2026-12-09T10:01:00Z'));
    await enqueue(store, 'a', '/p', {}, new Date('2026-12-09T10:00:00Z'));
    const api = server([201, 0]);
    expect(await flush(store, api.fetch, 'http://api')).toEqual({ sent: ['a'], rejected: [], pending: ['b'] });
  });

  test('a 422 the server will never accept is dropped, not retried forever', async () => {
    const store = new MemoryOutbox();
    await enqueue(store, 'bad', '/p', {});
    const result = await flush(store, server([422]).fetch, 'http://api');
    expect(result).toEqual({ sent: [], rejected: ['bad'], pending: [] });
    expect(await store.all()).toEqual([]);
  });

  test('429 is retried later, like a network failure', async () => {
    const store = new MemoryOutbox();
    await enqueue(store, 'r1', '/p', {});
    expect((await flush(store, server([429]).fetch, 'http://api')).pending).toEqual(['r1']);
  });
});
