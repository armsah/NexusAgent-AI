import { test, expect } from '@playwright/test';

test('execution requires a selected workflow', async ({ page }) => {
  await page.goto('/');

  await expect(page.getByRole('heading', {
    name: 'Durable agent execution'
  })).toBeVisible();

  await expect(page.getByText(
    'Select a workflow before executing agents.'
  )).toBeVisible();

  await expect(page.getByRole('button', {
    name: 'Execute / resume agents'
  })).toHaveCount(0);
});

test('real API exposes enabled approval discovery', async ({ page }) => {
  await page.goto('/');

  const capability = await page.request.get(
    '/api/dashboard/approval-capability'
  );

  expect(capability.status()).toBe(200);
  expect(await capability.json()).toEqual({ enabled: true });

  await expect(page.getByRole('heading', {
    name: 'Governed approvals'
  })).toBeVisible();

  await expect(page.getByLabel('Approval UUID')).toBeVisible();
});

test('unknown approval fails closed through the real API', async ({ page }) => {
  await page.goto('/');

  await page.getByLabel('Approval UUID').fill(
    'ffffffff-ffff-4fff-8fff-ffffffffffff'
  );

  const response = page.waitForResponse(r =>
    r.url().includes('/api/dashboard/approvals/ffffffff-') &&
    r.request().method() === 'GET'
  );

  await page.getByRole('button', {
    name: 'Inspect approval', exact: true
  }).click();

  expect((await response).status()).toBe(404);

  await expect(page.getByText(
    'Approval unavailable or not accessible.'
  )).toBeVisible();

  await expect(page.getByRole('button', {
    name: 'Approve action'
  })).toHaveCount(0);
});

test('real workflow supports execution inspection and approval discovery',
  async ({ page }) => {
    await page.goto('/');

    await page.getByLabel('Workflow UUID').fill(
      '18bf1fb4-662c-42d6-b0ca-80c9e4f12c4c'
    );

    await page.getByRole('button', {
      name: 'Inspect / refresh'
    }).click();

    await expect(page.getByRole('button', {
      name: 'Execute / resume agents'
    })).toBeVisible();

    await expect(page.getByRole('heading', {
      name: 'Workflow approvals'
    })).toBeVisible();

    const response = page.waitForResponse(r =>
      r.url().includes('/agents/executions/') &&
      r.request().method() === 'GET'
    );

    await page.getByRole('button', {
      name: 'Inspect execution', exact: true
    }).click();

    expect([200, 404]).toContain((await response).status());
  }
);