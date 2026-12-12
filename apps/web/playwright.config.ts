import { defineConfig } from '@playwright/test';

// Runs the app in mock mode so no service, gateway or Epic sandbox is needed. E2E_PORT moves it off 5173 when the live
// app is running there for a SMART launch.
const port = process.env.E2E_PORT ?? '5173';

export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  reporter: [['list']],
  use: { baseURL: `http://localhost:${port}`, viewport: { width: 1280, height: 860 }, colorScheme: 'light' },
  webServer: {
    command: `npm run dev -- --port ${port} --strictPort`,
    url: `http://localhost:${port}`,
    reuseExistingServer: !process.env.CI,
    env: { VITE_MOCK: '1' },
  },
  projects: [{ name: 'chromium', use: { browserName: 'chromium' } }],
});
