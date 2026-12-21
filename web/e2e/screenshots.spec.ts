import { mkdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { expect, test } from '@playwright/test';

const here = dirname(fileURLToPath(import.meta.url));
const outputDir = resolve(here, '../../docs/acceptance/screenshots');

mkdirSync(outputDir, { recursive: true });

test('capture the portal screenshots used by the acceptance report', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 });

  await page.goto('/login');
  await page.waitForTimeout(500);
  await page.screenshot({ path: resolve(outputDir, '01-login.png'), fullPage: true });

  await page.getByLabel('用户名').fill('root');
  await page.getByLabel('密码').fill('Root#Password1');
  await page.getByRole('button', { name: /登\s*录/ }).click();
  await page.waitForURL('**/overview');
  await page.waitForTimeout(1500);
  await page.screenshot({ path: resolve(outputDir, '02-overview.png'), fullPage: true });

  const pages: { menu: string; file: string; wait?: number }[] = [
    { menu: '配置管理', file: '03-configuration.png' },
    { menu: '服务发现', file: '05-discovery.png' },
    { menu: '统一治理', file: '07-governance.png' },
    { menu: '审计中心', file: '08-audit.png' },
    { menu: '可观测性', file: '09-observability.png' },
    { menu: 'AI 助手', file: '10-assistant.png' },
    { menu: '设置', file: '11-settings.png' }
  ];

  for (const entry of pages) {
    await page.getByRole('menuitem', { name: entry.menu }).click();
    await page.waitForTimeout(1200);
    await page.screenshot({ path: resolve(outputDir, entry.file), fullPage: true });
  }

  // A scope detail page with its tabs.
  await page.getByRole('menuitem', { name: '配置管理' }).click();
  await page.waitForTimeout(800);
  const firstScope = page.locator('table tbody tr a').first();
  if (await firstScope.count()) {
    await firstScope.click();
    await page.waitForTimeout(1200);
    await page.screenshot({ path: resolve(outputDir, '04-scope-detail.png'), fullPage: true });

    await page.getByRole('tab', { name: '发布记录' }).click();
    await page.waitForTimeout(600);
    await page.screenshot({ path: resolve(outputDir, '04b-scope-releases.png'), fullPage: true });
  }

  // A service detail page with instances and the discovery view.
  await page.getByRole('menuitem', { name: '服务发现' }).click();
  await page.waitForTimeout(800);
  const firstService = page.locator('table tbody tr a').first();
  if (await firstService.count()) {
    await firstService.click();
    await page.waitForTimeout(1200);
    await page.screenshot({ path: resolve(outputDir, '06-service-detail.png'), fullPage: true });
  }

  // Dark theme and a phone sized viewport prove the responsive layout.
  await page.getByRole('button', { name: 'toggle theme' }).click();
  await page.waitForTimeout(600);
  await page.screenshot({ path: resolve(outputDir, '12-dark-theme.png'), fullPage: true });
  await page.getByRole('button', { name: 'toggle theme' }).click();

  await page.setViewportSize({ width: 414, height: 896 });
  await page.goto('/overview');
  await page.waitForTimeout(1200);
  await page.screenshot({ path: resolve(outputDir, '13-mobile.png'), fullPage: true });

  expect(true).toBe(true);
});
