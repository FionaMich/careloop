import { defineConfig } from '@playwright/test';

// Runs the app in mock mode so no service, gateway or Epic sandbox is needed.
export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  reporter: [['list']],
  use: { baseURL: 'http://localhost:5173', viewport: { width: 1280, height: 860 }, colorScheme: 'light' },
  webServer: {
    command: 'npm run dev',
    url: 'http://localhost:5173',
    reuseExistingServer: !process.env.CI,
    env: { VITE_MOCK: '1' },
  },
  projects: [{ name: 'chromium', use: { browserName: 'chromium' } }],
});
