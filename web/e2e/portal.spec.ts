import { expect, test } from '@playwright/test';

const username = 'root';
const password = 'Root#Password1';

test.beforeAll(async ({ request }) => {
  // The host keeps its state between runs, so the first administrator may already
  // exist. A conflict is as good as a creation here.
  const response = await request.post('/api/v1/auth/bootstrap', {
    data: { username, password, displayName: 'Root', email: 'root@example.com' }
  });

  expect([201, 409]).toContain(response.status());
});

test('the portal signs in and drives every core page', async ({ page }) => {
  const pageErrors: string[] = [];
  page.on('pageerror', (error) => pageErrors.push(error.message));

  await page.goto('/login');
  // Ant Design inserts a space between the two characters of a CJK button label,
  // so the accessible names are matched with a tolerant pattern.
  await expect(page.getByRole('button', { name: /登\s*录/ })).toBeVisible();

  await page.getByLabel('用户名').fill(username);
  await page.getByLabel('密码').fill(password);
  await page.getByRole('button', { name: /登\s*录/ }).click();

  await page.waitForURL('**/overview');
  await expect(page.getByText('配置命名空间')).toBeVisible();
  await expect(page.getByText('最近配置变更')).toBeVisible();

  // Configuration: create a scope, publish it and open the detail page.
  await page.getByRole('menuitem', { name: '配置管理' }).click();
  await page.waitForURL('**/configuration');
  await page.getByRole('button', { name: '新建 Nacos 作用域' }).click();

  const dataId = `e2e-${Date.now()}.yaml`;
  await page.getByLabel('Data ID').fill(dataId);
  await page.getByRole('dialog').getByRole('button', { name: /新\s*建/ }).click();
  await expect(page.getByText(dataId)).toBeVisible();

  await page.getByText(dataId).click();
  await page.waitForURL('**/configuration/**');
  await expect(page.getByRole('tab', { name: '配置项' })).toBeVisible();
  await expect(page.getByRole('tab', { name: '发布记录' })).toBeVisible();

  // Service discovery: create a service and register an instance.
  await page.getByRole('menuitem', { name: '服务发现' }).click();
  await page.waitForURL('**/discovery');
  await page.getByRole('button', { name: '新建服务' }).click();

  const serviceName = `e2e-service-${Date.now()}`;
  await page.getByLabel('服务名').fill(serviceName);
  await page.getByRole('dialog').getByRole('button', { name: /新\s*建/ }).click();
  await expect(page.getByText(serviceName)).toBeVisible();

  await page.getByText(serviceName).click();
  await page.waitForURL('**/discovery/**');
  await page.getByRole('button', { name: '注册实例' }).first().click();
  await page.getByLabel('IP').fill('127.0.0.1');
  await page.getByLabel('端口').fill('19999');
  await page.getByRole('dialog').getByRole('button', { name: '注册实例' }).click();
  // The instance shows up in both the instance table and the discovery result.
  await expect(page.getByRole('cell', { name: '127.0.0.1' }).first()).toBeVisible();

  // The remaining pages must render their content.
  await page.getByRole('menuitem', { name: '统一治理' }).click();
  await page.waitForURL('**/governance');
  await expect(page.getByRole('tab', { name: '用户' })).toBeVisible();
  await expect(page.getByRole('tab', { name: '角色' })).toBeVisible();
  await expect(page.getByRole('tab', { name: '资源授权' })).toBeVisible();

  await page.getByRole('menuitem', { name: '审计中心' }).click();
  await page.waitForURL('**/audit');
  await expect(page.getByRole('columnheader', { name: '操作类型' })).toBeVisible();

  await page.getByRole('menuitem', { name: '可观测性' }).click();
  await page.waitForURL('**/observability');
  await expect(page.getByText('主机名')).toBeVisible();
  await expect(page.getByText('OpenObserve', { exact: true })).toBeVisible();

  await page.getByRole('menuitem', { name: '设置' }).click();
  await page.waitForURL('**/settings');
  await expect(page.getByText('平台信息')).toBeVisible();

  expect(pageErrors, `unexpected page errors: ${pageErrors.join('; ')}`).toEqual([]);
});
