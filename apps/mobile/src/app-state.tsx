import { createContext, useCallback, useContext, useEffect, useMemo, useState, type PropsWithChildren } from 'react';
import { getDb, type Db } from './db';
import { clearSession, loadSession, saveSession, type Session } from './session';
import { sync, type SyncOutcome } from './sync/sync';

interface AppState {
  ready: boolean;
  session: Session | null;
  db: Db | null;
  last: SyncOutcome | null;
  syncing: boolean;
  signIn(s: Session): Promise<void>;
  signOut(): Promise<void>;
  refresh(): Promise<void>;
}

const Ctx = createContext<AppState | null>(null);

export function AppProvider({ children }: PropsWithChildren) {
  const [ready, setReady] = useState(false);
  const [session, setSession] = useState<Session | null>(null);
  const [db, setDb] = useState<Db | null>(null);
  const [last, setLast] = useState<SyncOutcome | null>(null);
  const [syncing, setSyncing] = useState(false);

  useEffect(() => {
    Promise.all([getDb(), loadSession()]).then(([d, s]) => {
      setDb(d);
      setSession(s);
      setReady(true);
    });
  }, []);

  const refresh = useCallback(async () => {
    if (!db || !session) return;
    setSyncing(true);
    try {
      setLast(await sync(db, session.patientId));
    } finally {
      setSyncing(false);
    }
  }, [db, session]);

  useEffect(() => {
    void refresh();
  }, [refresh]);

  const value = useMemo<AppState>(
    () => ({
      ready, session, db, last, syncing, refresh,
      async signIn(s) {
        await saveSession(s);
        setSession(s);
      },
      async signOut() {
        await db?.wipe();
        await clearSession();
        setLast(null);
        setSession(null);
      },
    }),
    [ready, session, db, last, syncing, refresh],
  );
  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}

export function useApp(): AppState {
  const v = useContext(Ctx);
  if (!v) throw new Error('useApp outside AppProvider');
  return v;
}

/** Re-read a table whenever its inputs change or a sync finishes. */
export function useTable<T>(load: (db: Db, patientId: string) => Promise<T>, empty: T): [T, () => Promise<void>] {
  const { db, session, last } = useApp();
  const [value, setValue] = useState<T>(empty);
  const reload = useCallback(async () => {
    if (db && session) setValue(await load(db, session.patientId));
  }, [db, session, load]);
  useEffect(() => {
    void reload();
  }, [reload, last]);
  return [value, reload];
}
