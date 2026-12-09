import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router';
import { api, ApiError } from '../api';

// Epic opens this route with ?iss=<FHIR base>&launch=<token>. The backend builds the authorize URL and keeps the
// PKCE verifier and state; the browser only follows the redirect.
export function Launch() {
  const [params] = useSearchParams();
  const iss = params.get('iss');
  const launch = params.get('launch');
  const patientId = params.get('patientId') ?? '';
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!iss || !launch) return;
    api.smartAuthorize(iss, launch, patientId).then(
      ({ authorizeUrl }) => window.location.assign(authorizeUrl),
      (e: unknown) => setError(e instanceof ApiError ? `${e.problem.title ?? 'Could not start the Epic sign-in'} (${e.status})` : 'Could not reach CareLoop. Check the gateway is running.'),
    );
  }, [iss, launch, patientId]);

  if (!iss || !launch) {
    return (
      <div className="centre">
        <section className="panel notice" role="alert" aria-labelledby="launch-title">
          <h1 id="launch-title">This page opens from inside Epic</h1>
          <p>
            A SMART on FHIR launch carries two values, <code>iss</code> and <code>launch</code>, that Epic adds when a clinician opens
            CareLoop from a patient's chart. {!iss && !launch ? 'Both are missing' : !iss ? 'The iss value is missing' : 'The launch token is missing'} from this address, so there is no patient context to show.
          </p>
          <p className="muted">Open CareLoop from the chart, or go to the worklist to pick a patient.</p>
          <a className="button" href="/worklist">Go to the worklist</a>
        </section>
      </div>
    );
  }

  return (
    <div className="centre">
      <section className="panel notice" aria-live="polite">
        <h1>{error ? 'Epic sign-in did not start' : 'Opening the patient in Epic'}</h1>
        {error ? <p className="problem">{error}</p> : <p className="muted">Taking you to Epic to confirm access. This takes a moment.</p>}
      </section>
    </div>
  );
}
