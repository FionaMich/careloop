import { useState, type FormEvent } from 'react';
import { api, ApiError, type StoredReview } from '../api';
import { shortDateTime, useRemote } from '../hooks';
import { Loaded, Panel } from '../ui';

// datetime-local wants the clinician's local wall time without a zone.
const localNow = () => {
  const d = new Date();
  d.setSeconds(0, 0);
  return new Date(d.getTime() - d.getTimezoneOffset() * 60_000).toISOString().slice(0, 16);
};

type Errors = Record<string, string[]>;

/**
 * The structured chronic-care review, built by hand because Medblocks UI is no longer maintained.
 * The server turns these three numbers into an openEHR composition; the browser never sends openEHR paths.
 */
export function ReviewForm({ patientId, deceased }: { patientId: string; deceased: boolean }) {
  const [version, setVersion] = useState(0);
  const stored = useRemote(() => api.reviews(patientId), [patientId, version]);
  const [systolic, setSystolic] = useState('');
  const [diastolic, setDiastolic] = useState('');
  const [measuredAt, setMeasuredAt] = useState(localNow);
  const [errors, setErrors] = useState<Errors>({});
  const [status, setStatus] = useState<'idle' | 'saving' | 'saved' | 'failed'>('idle');
  const [problem, setProblem] = useState('');

  const submit = async (ev: FormEvent) => {
    ev.preventDefault();
    setStatus('saving');
    setErrors({});
    try {
      await api.recordReview(patientId, {
        systolic: systolic === '' ? null : Number(systolic),
        diastolic: diastolic === '' ? null : Number(diastolic),
        measuredAt: new Date(measuredAt).toISOString(),
      });
      setStatus('saved');
      setSystolic('');
      setDiastolic('');
      setVersion((v) => v + 1);
    } catch (e) {
      setStatus('failed');
      if (e instanceof ApiError && e.problem.errors) setErrors(e.problem.errors);
      setProblem(e instanceof ApiError ? (e.problem.detail ?? e.problem.title ?? e.message) : 'Could not reach CareLoop. Nothing was saved.');
    }
  };

  const fieldError = (name: string) => errors[name]?.[0] && <span className="field-error" id={`${name}-error`}>{errors[name][0]}</span>;

  return (
    <Panel title="Chronic care review" aside={<span className="muted">openEHR · EHRbase</span>}>
      {deceased ? (
        <p className="muted">This patient has died. New reviews are not recorded.</p>
      ) : (
        <form className="review" onSubmit={submit} noValidate>
          <fieldset className="review-pressure">
            <legend>Blood pressure, seated</legend>
            <label>Systolic
              <span className="with-unit">
                <input name="systolic" inputMode="numeric" value={systolic} onChange={(e) => setSystolic(e.target.value)} aria-invalid={!!errors.systolic} aria-describedby={errors.systolic ? 'systolic-error' : undefined} />
                <span className="unit">mmHg</span>
              </span>
              {fieldError('systolic')}
            </label>
            <label>Diastolic
              <span className="with-unit">
                <input name="diastolic" inputMode="numeric" value={diastolic} onChange={(e) => setDiastolic(e.target.value)} aria-invalid={!!errors.diastolic} aria-describedby={errors.diastolic ? 'diastolic-error' : undefined} />
                <span className="unit">mmHg</span>
              </span>
              {fieldError('diastolic')}
            </label>
            <label>Measured
              <input name="measuredAt" type="datetime-local" value={measuredAt} max={localNow()} onChange={(e) => setMeasuredAt(e.target.value)} aria-invalid={!!errors.measuredAt} />
              {fieldError('measuredAt')}
            </label>
          </fieldset>
          <div className="review-actions">
            <button type="submit" className="button" disabled={status === 'saving'}>{status === 'saving' ? 'Saving' : 'Save review'}</button>
            <span aria-live="polite" className="muted">
              {status === 'saved' && 'Saved to the openEHR record'}
              {status === 'failed' && !Object.keys(errors).length && <span className="problem">{problem}</span>}
            </span>
          </div>
        </form>
      )}
      <Loaded remote={stored} empty="No reviews recorded yet.">
        {(rows: StoredReview[]) => (
          <ol className="review-history" aria-label="Recorded reviews">
            {rows.map((r) => (
              <li key={r.compositionUid}>
                <span className="num">{r.systolic}/{r.diastolic} <span className="muted">mmHg</span></span>
                <span className="muted">{shortDateTime(r.measuredAt)}</span>
                <span className="muted num" title={r.compositionUid}>{r.compositionUid.slice(0, 8)}</span>
              </li>
            ))}
          </ol>
        )}
      </Loaded>
    </Panel>
  );
}
