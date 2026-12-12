import { useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router';
import { api } from '../api';

// Epic's published sandbox patients (fhir.epic.com, docId=testpatients) whose charts hold what CareLoop reads.
// Synthetic records owned by Epic; only the name and FHIR id are kept here.
const sandboxPatients = [
  { id: 'eq081-VQEgP8drUUqCWzHfw3', name: 'Derrick Lin', holds: 'conditions and medicines' },
  { id: 'eIXesllypH3M9tAA5WdJftQ3', name: 'Linda Ross', holds: 'conditions, medicines and vital signs' },
  { id: 'e0w0LEDCYtfckT6N.CkJKCw3', name: 'Warren McGinnis', holds: 'conditions, allergies, labs and vital signs' },
  { id: 'egqBHVfQlt4Bw3XGXoxVxHg3', name: 'Elijah Davis', holds: 'conditions, allergies and medicines' },
  { id: 'erXuFYUfucBZaryVksYEcMg3', name: 'Camila Lopez', holds: 'medicines and labs' },
];

// Epic opens this route with ?iss=<FHIR base>&launch=<token>. The backend builds the authorize URL and keeps the
// PKCE verifier and state; the browser only follows the redirect.
export function Launch() {
  const [params] = useSearchParams();
  const iss = params.get('iss');
  const launch = params.get('launch');
  const patientId = params.get('patientId') ?? '';

  // Once only: StrictMode runs effects twice in development, and two authorize redirects start two Epic sign-ins,
  // which Epic refuses ("another process already logged in on the same browser").
  const started = useRef(false);
  // No default: linking the wrong chart is the risk, so the clinician must pick one on purpose.
  const [epicPatient, setEpicPatient] = useState<string | null>(null);
  const [signingIn, setSigningIn] = useState(false);
  const chosen = sandboxPatients.find((p) => p.id === epicPatient);
  useEffect(() => {
    if (!iss || !launch || started.current) return;
    started.current = true;
    window.location.assign(api.smartAuthorizeUrl(iss, launch, patientId));
  }, [iss, launch, patientId]);

  if (iss && !launch && patientId) {
    return (
      <div className="centre">
        <section className="panel notice" aria-labelledby="standalone-title">
          <h1 id="standalone-title">Sign in to Epic</h1>
          <p>
            This is a standalone launch: you sign in on Epic's page with a clinician test user, so no chart is open and Epic
            does not say which patient you mean. Choose the Epic test patient to link; CareLoop links it only once Epic lets
            your sign-in read that chart.
          </p>
          <fieldset className="choices">
            <legend>Epic sandbox patient <span className="synthetic">Synthetic</span></legend>
            {sandboxPatients.map((p) => (
              <label key={p.id}>
                <input type="radio" name="epicPatient" value={p.id} checked={epicPatient === p.id} onChange={() => setEpicPatient(p.id)} />
                <span>{p.name}</span> <span className="muted">{p.holds}</span>
              </label>
            ))}
          </fieldset>
          {chosen ? (
            <a
              className="button"
              href={api.smartAuthorizeUrl(iss, null, patientId, chosen.id)}
              aria-disabled={signingIn}
              // A second click would start a second Epic sign-in, which Epic refuses.
              onClick={(e) => { if (signingIn) e.preventDefault(); setSigningIn(true); }}
            >
              Sign in with Epic and link {chosen.name}
            </a>
          ) : (
            <p className="muted">Choose a patient to continue.</p>
          )}
        </section>
      </div>
    );
  }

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
        <h1>Opening the patient in Epic</h1>
        <p className="muted">Taking you to Epic to confirm access. This takes a moment.</p>
      </section>
    </div>
  );
}
