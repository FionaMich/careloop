import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

// Port 5173 is fixed: Epic's registered redirect URI is http://localhost:5173/smart/callback.
export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    // Run with VITE_API_BASE_URL= (empty) to call the gateway same-origin, so a live Epic launch needs no CORS on the gateway.
    proxy: Object.fromEntries(['/care-record', '/readings', '/care-coordination', '/epic-integration'].map((p) => [p, 'http://localhost:8080'])),
  },
  build: { target: 'es2024' },
});
