import Constants from 'expo-constants';
import { Platform } from 'react-native';
import type { AlertView, MedicineResponse, PatientResponse, ReadingView } from '../domain/types';

/** The YARP gateway. Each service sits under its prefix, then /v1 (gateway/src/CareLoop.Gateway/appsettings.json). */
export const API_URL = resolveApiUrl(process.env.EXPO_PUBLIC_API_URL ?? 'http://localhost:8080', Constants.expoConfig?.hostUri);

/** On a phone, localhost is the phone; swap it for the laptop that Metro is serving from, which is where the gateway runs. */
export function resolveApiUrl(configured: string, hostUri: string | undefined, os: string = Platform.OS): string {
  const url = configured.replace(/\/$/, '');
  const devHost = hostUri?.split(':')[0];
  if (os === 'web' || !devHost || !/\/\/(localhost|127\.0\.0\.1)(:|$)/.test(url)) return url;
  return url.replace(/\/\/(localhost|127\.0\.0\.1)/, `//${devHost}`);
}

export const PATHS = {
  recordReading: '/readings/v1/readings',
  readings: (patientId: string) => `/readings/v1/patients/${patientId}/readings`,
  alerts: (patientId: string) => `/readings/v1/patients/${patientId}/alerts`,
  patient: (patientId: string) => `/care-record/v1/patients/${patientId}`,
  medicines: (patientId: string) => `/care-record/v1/patients/${patientId}/medicines`,
  // A POST so the MRN, which is patient data, never appears in a URL or an access log.
  searchPatient: '/care-record/v1/patients/_search',
};

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(API_URL + path, { ...init, headers: { 'content-type': 'application/json', ...init?.headers } });
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
  return (await res.json()) as T;
}

export const api = {
  findPatientByMrn: (mrn: string) => request<PatientResponse[]>(PATHS.searchPatient, { method: 'POST', body: JSON.stringify({ mrn }) }),
  patient: (id: string) => request<PatientResponse>(PATHS.patient(id)),
  medicines: (id: string) => request<MedicineResponse[]>(PATHS.medicines(id)),
  readings: (id: string) => request<ReadingView[]>(PATHS.readings(id)),
  alerts: (id: string) => request<AlertView[]>(PATHS.alerts(id)),
};

/** A failed fetch means the phone never reached the gateway; an HTTP status means it did and a service behind it answered. */
export function signInError(e: unknown): string {
  const msg = e instanceof Error ? e.message : '';
  const status = /^HTTP (\d{3})/.exec(msg)?.[1];
  if (status && status.startsWith('5')) return `CareLoop is still starting up on the laptop. Try again in a minute (gateway HTTP ${status}).`;
  if (status) return `The gateway refused the request (HTTP ${status}).`;
  // Native fetch says "Network request failed", Chrome "Failed to fetch", Safari "Load failed".
  if (/network|failed to fetch|load failed/i.test(msg) || msg === '') return `Cannot reach the CareLoop gateway at ${API_URL}. Check the laptop is on the same Wi-Fi and port 8080 is open.`;
  return msg;
}
