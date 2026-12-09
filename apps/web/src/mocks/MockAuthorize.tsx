import { Navigate, useSearchParams } from 'react-router';
import { RUTH } from './index';

// Mock mode only: plays the backend's redirect to Epic and Epic's redirect back, so the launch flow runs end to end.
export function MockAuthorize() {
  const [params] = useSearchParams();
  const state = params.get('patientId') || RUTH;
  return <Navigate to={`/smart/callback?code=mock-code&state=${encodeURIComponent(state)}`} replace />;
}
