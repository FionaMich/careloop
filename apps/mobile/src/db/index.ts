import { Platform } from 'react-native';
import type { OutboxStore } from '../sync/queue';
import { CARE_PLAN_DDL, sqliteCarePlan, type CarePlanTable } from './carePlan';
import { CHECK_INS_DDL, sqliteCheckIns, type CheckInsTable } from './checkIns';
import { MEDICINE_EVENTS_DDL, MEDICINE_EVENTS_MIGRATE, sqliteMedicineEvents, type MedicineEventsTable } from './medicineEvents';
import { OUTBOX_DDL, sqliteOutbox } from './outbox';
import { READINGS_DDL, sqliteReadings, type ReadingsTable } from './readings';
import type { Sql } from './sql';

export interface Db {
  readings: ReadingsTable;
  medicineEvents: MedicineEventsTable;
  carePlan: CarePlanTable;
  checkIns: CheckInsTable;
  outbox: OutboxStore;
  /** Sign-out and revocation: the device is a cache, so everything goes. */
  wipe(): Promise<void>;
}

const TABLES = ['readings', 'medicine_events', 'medicines', 'check_ins', 'outbox'];
const DDL = [READINGS_DDL, MEDICINE_EVENTS_DDL, CARE_PLAN_DDL, CHECK_INS_DDL, OUTBOX_DDL];
const DB_KEY_NAME = 'careloop.dbkey';

let opened: Promise<Db> | null = null;

/** True when the device has no encrypted store (web, or Expo Go without the SQLCipher build): data is kept in memory only. */
export let inMemory = Platform.OS === 'web';

export function getDb(): Promise<Db> {
  opened ??= inMemory ? memory() : openSqlite().catch((e) => {
    // Expo Go ships without the ExpoSQLite/ExpoCrypto native modules this SDK build needs; a development build has them.
    console.warn('Encrypted store unavailable, keeping data in memory for this session', e?.message ?? e);
    inMemory = true;
    return memory();
  });
  return opened;
}

const memory = () => import('./memory').then((m) => m.memoryDb());

async function openSqlite(): Promise<Db> {
  const SQLite = await import('expo-sqlite');
  const SecureStore = await import('expo-secure-store');
  const Crypto = await import('expo-crypto');
  const db = await SQLite.openDatabaseAsync('careloop.db', { useNewConnection: true });

  // The app.json plugin turns on SQLCipher; the key lives only in the device keychain, so the file on disk is unreadable without it.
  let key = await SecureStore.getItemAsync(DB_KEY_NAME);
  if (!key) {
    // Hermes has no WebCrypto; expo-crypto reads the platform's secure random source.
    const bytes = await Crypto.getRandomBytesAsync(32);
    key = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
    await SecureStore.setItemAsync(DB_KEY_NAME, key);
  }
  await db.execAsync(`PRAGMA key = "x'${key}'"`);

  const sql: Sql = {
    run: (s, p = []) => db.runAsync(s, p),
    all: (s, p = []) => db.getAllAsync(s, p),
  };
  for (const ddl of DDL) await sql.run(ddl);
  await sql.run(MEDICINE_EVENTS_MIGRATE).catch(() => undefined);
  return {
    readings: sqliteReadings(sql),
    medicineEvents: sqliteMedicineEvents(sql),
    carePlan: sqliteCarePlan(sql),
    checkIns: sqliteCheckIns(sql),
    outbox: sqliteOutbox(sql),
    wipe: async () => {
      for (const t of TABLES) await sql.run(`DELETE FROM ${t}`);
    },
  };
}
