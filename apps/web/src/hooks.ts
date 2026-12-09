import { useEffect, useState } from 'react';
import { ApiError } from './api';

export type Remote<T> = { state: 'loading' } | { state: 'ok'; data: T } | { state: 'error'; status: number; message: string };

// One hook for every panel, so loading and problem-details errors render the same way everywhere.
export function useRemote<T>(load: () => Promise<T>, deps: unknown[]): Remote<T> {
  const [remote, setRemote] = useState<Remote<T>>({ state: 'loading' });
  useEffect(() => {
    let live = true;
    setRemote({ state: 'loading' });
    load().then(
      (data) => live && setRemote({ state: 'ok', data }),
      (e: unknown) => live && setRemote({ state: 'error', status: e instanceof ApiError ? e.status : 0, message: e instanceof ApiError ? (e.problem.detail ?? e.problem.title ?? e.message) : 'Could not reach the service' }),
    );
    return () => { live = false; };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, deps);
  return remote;
}

const dateFmt = new Intl.DateTimeFormat('en-US', { month: 'short', day: 'numeric' });
const dateTimeFmt = new Intl.DateTimeFormat('en-US', { month: 'short', day: 'numeric', hour: 'numeric', minute: '2-digit' });
export const shortDate = (iso: string) => dateFmt.format(new Date(iso));
export const shortDateTime = (iso: string) => dateTimeFmt.format(new Date(iso));
export const ageOn = (birthDate: string, now = new Date()) => {
  const b = new Date(birthDate);
  const had = now.getMonth() > b.getMonth() || (now.getMonth() === b.getMonth() && now.getDate() >= b.getDate());
  return now.getFullYear() - b.getFullYear() - (had ? 0 : 1);
};
