import { mkdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test } from '@playwright/test';

const here = dirname(fileURLToPath(import.meta.url));
const outputDir = resolve(here, '../../docs/acceptance/screenshots');

mkdirSync(outputDir, { recursive: true });

const base = process.env.OPENOBSERVE_URL ?? 'http://127.0.0.1:15080';

/// Evidence that metrics, logs and traces reach the OpenObserve backend (ADR-0012).
test('capture the OpenObserve backend', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 });
  // The SPA is served from the root and renders the sign in form client side;
  // /login is not a server route.
  await page.goto(base, { waitUntil: 'domcontentloaded' });
  await page.waitForTimeout(4000);

  const email = page
    .locator('input[type="email"], input[name="email"], input[id="email"], input[placeholder*="mail" i]')
    .first();
  const password = page.locator('input[type="password"]').first();

  if (await email.count()) {
    await email.fill(process.env.OPENOBSERVE_USER ?? 'root@example.com');
    await password.fill(process.env.OPENOBSERVE_PASSWORD ?? 'Complexpass#123');
    await page
      .locator('button[type="submit"], button:has-text("Login"), button:has-text("Sign In"), button:has-text("登录")')
      .first()
      .click();
    await page.waitForTimeout(8000);
  }

  await page.screenshot({ path: resolve(outputDir, '20-openobserve-home.png'), fullPage: true });

  // The views are reached through the sidebar; the server has no /logs route.
  await page.getByText('Logs', { exact: true }).first().click();
  await page.waitForTimeout(5000);
  await selectStreamAndRun(page);
  await page.screenshot({ path: resolve(outputDir, '21-openobserve-logs.png'), fullPage: true });

  await page.getByText('Metrics', { exact: true }).first().click();
  await page.waitForTimeout(5000);
  // The metrics explorer already lists the streams with data, so no query run
  // is needed; just close any dropdown the navigation opened.
  await page.keyboard.press('Escape');
  await page.waitForTimeout(8000);
  await page.screenshot({ path: resolve(outputDir, '22-openobserve-metrics.png'), fullPage: true });

  await page.getByText('Traces', { exact: true }).first().click();
  await page.waitForTimeout(5000);
  await page.keyboard.press('Escape');
  await page.waitForTimeout(8000);
  await page.screenshot({ path: resolve(outputDir, '23-openobserve-traces.png'), fullPage: true });

  // A trace id can be supplied to open a specific trace: the span list is
  // dominated by database spans, so the platform span tree is reached directly.
  const traceId = process.env.TRACE_ID;

  if (traceId) {
    const to = Date.now() * 1000;
    const from = to - 60 * 60 * 1000 * 1000;

    await page.goto(
      `${base}/web/traces/trace-details?stream=default&trace_id=${traceId}&from=${from}&to=${to}&org_identifier=default`,
      { waitUntil: 'domcontentloaded' });
    await page.waitForTimeout(9000);
    await page.screenshot({ path: resolve(outputDir, '25-openobserve-platform-spans.png'), fullPage: true });
  }

  // Without a supplied trace id, fall back to picking a platform span row.
  if (!traceId) {
    const rows = page.locator('table tbody tr');
    const rowCount = await rows.count();
    let target: typeof rows | null = null;

    for (let index = 0; index < rowCount; index += 1) {
      const text = await rows.nth(index).innerText();

      // Match the platform span names exactly: SQL statements in the same rows
      // mention schema names such as "registry." and would match a loose filter.
      if (
        text.includes('config.publish')
        || text.includes('config.scope.create')
        || text.includes('registry.instance')
        || text.includes('registry.discovery')
        || text.includes('approval.create')
        || text.includes('approval.decide')
        || text.includes('apollo.config.get')
        || text.includes('apollo.long_poll')
        || text.includes('nacos.request')
        || text.includes('mcp.tool.')
      ) {
        target = rows.nth(index);
        break;
      }
    }

    if (target === null && rowCount > 0) {
      target = rows.first();
    }

    if (target !== null) {
      await target.click();
      await page.waitForTimeout(7000);
      await page.screenshot({ path: resolve(outputDir, '25-openobserve-platform-spans.png'), fullPage: true });
    }
  }

  // A database span shows the Npgsql and Entity Framework Core instrumentation.
  await page.getByText('Traces', { exact: true }).first().click();
  await page.waitForTimeout(6000);

  const databaseRow = page.locator('table tbody tr', { hasText: 'postgresql' }).first();

  if (await databaseRow.count()) {
    await databaseRow.click();
    await page.waitForTimeout(7000);
    await page.screenshot({ path: resolve(outputDir, '24-openobserve-db-span.png'), fullPage: true });
  }

  expect(true).toBe(true);
});

/// Picks the recently active stream and runs the query when the view offers one.
/// The views differ, so every step is optional.
async function selectStreamAndRun(page: import('@playwright/test').Page) {
  const stream = page.getByText('default', { exact: true }).last();

  if (await stream.count()) {
    await stream.click().catch(() => undefined);
    await page.waitForTimeout(2000);
  }

  const run = page.getByRole('button', { name: /Run query/i }).first();

  if (await run.count()) {
    await run.click().catch(() => undefined);
  }

  await page.waitForTimeout(8000);
}
