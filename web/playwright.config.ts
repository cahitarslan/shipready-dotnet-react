import { defineConfig } from '@playwright/test';

// Smoke test against a running stack (docker compose up). It uses the Chrome already installed on
// the machine (channel "chrome"), so no Playwright browser download is needed.
// E2E_BASE_URL defaults to the compose HTTPS port; the local certificate is self-signed.
export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  retries: 0,
  reporter: 'list',
  use: {
    baseURL: process.env.E2E_BASE_URL ?? 'https://localhost:8543',
    channel: 'chrome',
    headless: true,
    ignoreHTTPSErrors: true,
  },
});
