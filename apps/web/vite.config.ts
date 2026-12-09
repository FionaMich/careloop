import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

// Port 5173 is fixed: Epic's registered redirect URI is http://localhost:5173/smart/callback.
export default defineConfig({
  plugins: [react()],
  server: { port: 5173, strictPort: true },
  build: { target: 'es2024' },
});
