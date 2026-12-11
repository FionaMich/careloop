import '@fontsource-variable/inter';
import '@careloop/design-tokens/tokens.css';
import './styles.css';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { createBrowserRouter, RouterProvider } from 'react-router';
import { App } from './App';
import { Callback } from './routes/Callback';
import { Journeys } from './routes/Journeys';
import { Launch } from './routes/Launch';
import { PatientView } from './routes/Patient';
import { Worklist } from './routes/Worklist';
import { MockAuthorize } from './mocks/MockAuthorize';
import { initTheme } from './theme';

initTheme();
if (import.meta.env.VITE_MOCK === '1') {
  const { installMockFetch } = await import('./mocks');
  installMockFetch();
}

const router = createBrowserRouter([
  {
    element: <App />,
    children: [
      { path: '/', element: <Worklist /> },
      { path: '/worklist', element: <Worklist /> },
      { path: '/journeys', element: <Journeys /> },
      { path: '/launch', element: <Launch /> },
      { path: '/smart/callback', element: <Callback /> },
      { path: '/patients/:id', element: <PatientView /> },
      ...(import.meta.env.VITE_MOCK === '1' ? [{ path: '/epic-integration/v1/smart/authorize', element: <MockAuthorize /> }] : []),
    ],
  },
]);

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <RouterProvider router={router} />
  </StrictMode>,
);
