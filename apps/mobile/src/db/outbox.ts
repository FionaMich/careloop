// Conflict rule: none. The outbox is this device's own queue; the item id is the record id and the server deduplicates on it.
import type { OutboxItem, OutboxStore } from '../sync/queue';
import type { Sql } from './sql';

export const OUTBOX_DDL = `CREATE TABLE IF NOT EXISTS outbox (
  id TEXT PRIMARY KEY, path TEXT NOT NULL, body TEXT NOT NULL, attempts INTEGER NOT NULL, created_at TEXT NOT NULL)`;

interface Row { id: string; path: string; body: string; attempts: number; created_at: string }

export function sqliteOutbox(sql: Sql): OutboxStore {
  return {
    async all() {
      const rows = await sql.all<Row>('SELECT * FROM outbox ORDER BY created_at');
      return rows.map((r) => ({ id: r.id, path: r.path, body: r.body, attempts: r.attempts, createdAt: r.created_at }));
    },
    put: (i: OutboxItem) => sql.run('INSERT OR REPLACE INTO outbox VALUES (?,?,?,?,?)', [i.id, i.path, i.body, i.attempts, i.createdAt]).then(() => undefined),
    remove: (id) => sql.run('DELETE FROM outbox WHERE id = ?', [id]).then(() => undefined),
    bump: (id) => sql.run('UPDATE outbox SET attempts = attempts + 1 WHERE id = ?', [id]).then(() => undefined),
  };
}
