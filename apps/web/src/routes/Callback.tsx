import { useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router';
import { api, ApiError } from '../api';

// Epic redirects here with ?code=&state=. Both go straight to the backend, which exchanges the code for the access
// token and keeps it server-side; the browser only learns which patient was launched.
export function Callback() {
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const code = params.get('code');
  const state = params.get('state');
  const epicError = params.get('error');
  const [error, setError] = useState<string | null>(epicError ? `Epic refused the launch (${epicError})` : null);

  useEffect(() => {
    if (!code || !state || epicError) return;
    api.smartCallback(code, state).then(
      ({ patientId }) => navigate(`/patients/${patientId}`, { replace: true }),
      (e: unknown) => setError(e instanceof ApiError ? `${e.problem.title ?? 'Could not complete the sign-in'} (${e.status})` : 'Could not reach CareLoop.'),
    );
  }, [code, state, epicError, navigate]);

  const missing = !code || !state;
  return (
    <div className="centre">
      <section className="panel notice" aria-live="polite" role={error || missing ? 'alert' : undefined}>
        <h1>{error ? 'Sign-in did not complete' : missing ? 'Nothing to complete' : 'Finishing the Epic sign-in'}</h1>
        {error ? <p className="problem">{error}</p> : missing ? <p className="muted">This address is only reached from Epic's sign-in page.</p> : <p className="muted">Confirming the launch with CareLoop.</p>}
        {(error || missing) && <a className="button" href="/worklist">Go to the worklist</a>}
      </section>
    </div>
  );
}
