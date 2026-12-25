import { defineConfig, devices } from '@playwright/test';

// The smoke test drives a real browser against a running portal and host. It uses
// the browser that is already installed on the machine instead of downloading one,
// so it works in restricted environments.
export default defineConfig({
  testDir: './e2e',
  timeout: 90_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  reporter: [['list']],
  use: {
    baseURL: process.env.PORTAL_URL ?? 'http://127.0.0.1:5173',
    headless: true,
    trace: 'off'
  },
  projects: [
    {
      name: 'chrome',
      // Local runs use the installed Chrome; CI sets PLAYWRIGHT_CHANNEL=chromium
      // to use the browser provisioned by `playwright install chromium`.
      use: { ...devices['Desktop Chrome'], channel: process.env.PLAYWRIGHT_CHANNEL ?? 'chrome' }
    }
  ]
});
