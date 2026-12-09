import { Platform } from 'react-native';
import * as SecureStore from 'expo-secure-store';

/** The signed-in patient. Identity always comes from here, never from a model's tool arguments or a URL. */
export interface Session {
  patientId: string;
  displayName: string;
}

const KEY = 'careloop.session';

// shortcut: SecureStore has no web implementation, so the web preview keeps the session in localStorage; upgrade when a web sign-in exists.
const store = Platform.OS === 'web'
  ? {
      get: async () => globalThis.localStorage?.getItem(KEY) ?? null,
      set: async (v: string) => globalThis.localStorage?.setItem(KEY, v),
      del: async () => globalThis.localStorage?.removeItem(KEY),
    }
  : {
      get: () => SecureStore.getItemAsync(KEY),
      set: (v: string) => SecureStore.setItemAsync(KEY, v),
      del: () => SecureStore.deleteItemAsync(KEY),
    };

export async function loadSession(): Promise<Session | null> {
  const raw = await store.get();
  return raw ? (JSON.parse(raw) as Session) : null;
}

export const saveSession = (s: Session) => store.set(JSON.stringify(s));
export const clearSession = () => store.del();
