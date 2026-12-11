import type { ReactNode } from 'react';
import type { AlertStatus, CaseState, Priority, ReadingKind } from './api';
import type { Remote } from './hooks';

// Clinical state maps to one of four semantic colours. The registry is the only place that decides which.
export type Tone = 'high' | 'medium' | 'low' | 'inRange' | 'neutral';
export const priorityTone: Record<Priority, Tone> = { Urgent: 'high', High: 'high', Medium: 'medium', Low: 'low' };
export const alertTone: Record<AlertStatus, Tone> = { Raised: 'high', Acknowledged: 'medium', Closed: 'inRange' };
export const caseStateLabel: Record<CaseState, string> = { Open: 'Open', InProgress: 'In progress', Closed: 'Closed' };
export const kindLabel: Record<ReadingKind, string> = { BloodPressure: 'Blood pressure', Glucose: 'Glucose', Weight: 'Weight', HeartRate: 'Heart rate' };
export const programmeLabel: Record<string, string> = { Hypertension: 'Hypertension', Diabetes: 'Diabetes', HeartFailure: 'Heart failure', NotEnrolled: 'Not enrolled' };
export const reasonKindLabel: Record<string, string> = { AlertRaised: 'Alert raised', MissedCheckIn: 'Missed check-in', ReferralOverdue: 'Referral overdue' };
// Tone to the CSS variable that paints it, for SVG and inline styles that cannot use the .tone-* classes.
export const toneVar: Record<Tone, string> = { high: 'var(--cl-color-high)', medium: 'var(--cl-color-medium)', low: 'var(--cl-color-low)', inRange: 'var(--cl-color-in-range)', neutral: 'var(--cl-color-text-muted)' };
// Reason codes are machine codes from care-coordination; this spells them for a clinician.
export const reasonText = (code: string) => code.replace(/-/g, ' ').replace(/^./, (c) => c.toUpperCase());

export const Tag = ({ tone, children }: { tone: Tone; children: ReactNode }) => <span className={`tag tone-${tone}`}>{children}</span>;

export function Panel({ title, aside, children }: { title: string; aside?: ReactNode; children: ReactNode }) {
  return (
    <section className="panel" aria-labelledby={`panel-${title}`}>
      <header className="panel-head">
        <h2 id={`panel-${title}`}>{title}</h2>
        {aside}
      </header>
      {children}
    </section>
  );
}

export function Loaded<T>({ remote, children, empty }: { remote: Remote<T>; children: (data: T) => ReactNode; empty?: string }) {
  if (remote.state === 'loading') return <p className="muted" aria-busy="true">Loading</p>;
  if (remote.state === 'error') return <p className="problem" role="alert">{remote.status ? `${remote.message} (${remote.status})` : remote.message}</p>;
  if (Array.isArray(remote.data) && remote.data.length === 0 && empty) return <p className="muted">{empty}</p>;
  return <>{children(remote.data)}</>;
}
