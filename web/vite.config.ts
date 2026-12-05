import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

// In development the SPA runs on the Vite dev server and proxies /api and /health to the API, so
// the browser still sees one origin and the HttpOnly session cookie works. In production the API
// serves the built files from wwwroot (same origin, no proxy, no CORS).
const apiOrigin = process.env.API_ORIGIN ?? 'https://localhost:7443';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': { target: apiOrigin, secure: false },
      '/health': { target: apiOrigin, secure: false },
    },
  },
  build: {
    sourcemap: false,
  },
  test: {
    include: ['src/**/*.test.ts'],
    environment: 'node',
    testTimeout: 120_000,
  },
});
