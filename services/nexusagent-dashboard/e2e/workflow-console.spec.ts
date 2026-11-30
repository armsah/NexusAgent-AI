import { expect, test, type Page } from '@playwright/test';
import { randomUUID } from 'node:crypto';

const workflowId = process.env['NEXUS_E2E_WORKFLOW_ID'];

if (!workflowId || !/^[0-9a-f-]{36}$/i.test(workflowId)) {
  throw new Error('NEXUS_E2E_WORKFLOW_ID must identify a local acceptance workflow.');
}

async function inspect(page: Page, id: string): Promise<void> {
  await page.getByLabel('Workflow UUID').fill(id);
  await page.getByRole('button', { name: 'Inspect / refresh' }).click();
}

test('renders the actual application without uncaught browser errors', async ({ page }) => {
  const errors: string[] = [];

  page.on('pageerror', error => errors.push(error.message));

  await page.goto('/');

  await expect(page.getByRole('heading', { name: 'NexusAgent AI' })).toBeVisible();
  await expect(page.getByText('Production authentication is not enabled.', {
    exact: false,
  })).toBeVisible();

  await expect(page.getByRole('button', { name: 'Create workflow' })).toBeDisabled();
  expect(errors).toEqual([]);
});

test('retrieves the actual PostgreSQL-backed workflow through the browser', async ({ page }) => {
  await page.goto('/');

  const responsePromise = page.waitForResponse(response =>
    response.url().endsWith(`/api/workflows/${workflowId}`)
      && response.request().method() === 'GET',
  );

  await inspect(page, workflowId);

  const response = await responsePromise;

  expect(response.status()).toBe(200);

  const body = await response.json();

  expect(body.id).toBe(workflowId);
  expect(body.status).toBe('Created');
  expect(body.tenantId).toBe('local-development');
  expect(body.requesterId).toBe('local-developer');

  await expect(page.getByRole('heading', { name: 'Workflow details' })).toBeVisible();
  await expect(page.getByText(workflowId, { exact: true })).toBeVisible();
  await expect(page.getByText('Created', { exact: true }).first()).toBeVisible();
  await expect(page.getByText('No execution steps recorded.')).toBeVisible();

  await page.getByRole('button', { name: 'Stop monitoring' }).click();
});

test('polls the real API and stops subsequent requests after cancellation', async ({ page }) => {
  let requests = 0;

  page.on('request', request => {
    if (request.method() === 'GET'
        && request.url().endsWith(`/api/workflows/${workflowId}`)) {
      requests++;
    }
  });

  await page.goto('/');
  await inspect(page, workflowId);

  await expect.poll(() => requests, {
    timeout: 12000,
  }).toBeGreaterThanOrEqual(2);

  await page.getByRole('button', { name: 'Stop monitoring' }).click();

  await expect(page.getByText('Monitoring stopped', {
    exact: true,
  })).toBeVisible();

  const stoppedCount = requests;

  // Observe longer than one complete five-second polling interval.
  await page.waitForTimeout(6000);

  expect(requests).toBe(stoppedCount);
});

test('handles a real missing-workflow HTTP 404 without displaying fabricated data', async ({ page }) => {
  const missing = randomUUID();

  await page.goto('/');

  const responsePromise = page.waitForResponse(response =>
    response.url().endsWith(`/api/workflows/${missing}`),
  );

  await inspect(page, missing);

  const response = await responsePromise;

  expect(response.status()).toBe(404);

  await expect(page.getByRole('alert')).toHaveText(
    'Workflow unavailable or not accessible.',
  );

  await expect(page.getByText(
    'Create or inspect a workflow to view its recorded state.',
  )).toBeVisible();

  await expect(page.getByRole('button', {
    name: 'Stop monitoring', exact: true
  })).toBeDisabled();

  await expect(page.getByText(
    'Monitoring stopped', { exact: true }
  )).toBeVisible();
});

test('rejects invalid identifiers without making a workflow request', async ({ page }) => {
  let requests = 0;

  page.on('request', request => {
    if (request.url().includes('/api/workflows/')) {
      requests++;
    }
  });

  await page.goto('/');
  await inspect(page, '../admin');

  await expect(page.getByRole('alert')).toHaveText(
    'Enter a valid nonempty workflow UUID.',
  );

  expect(requests).toBe(0);
});

test('supports keyboard navigation and a narrow mobile viewport', async ({ page }) => {
  await page.setViewportSize({ width: 375, height: 812 });
  await page.goto('/');

  await page.keyboard.press('Tab');
  await expect(page.getByLabel('Workflow request')).toBeFocused();

  await page.keyboard.press('Tab');
  await expect(page.getByLabel('Workflow UUID')).toBeFocused();

  const dimensions = await page.evaluate(() => ({
    content: document.documentElement.scrollWidth,
    viewport: document.documentElement.clientWidth,
  }));

  expect(dimensions.content).toBeLessThanOrEqual(dimensions.viewport);

  await expect(page.getByRole('heading', { name: 'Create workflow' })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Inspect workflow' })).toBeVisible();
});

test('does not expose client-controlled identities or ungoverned approval actions', async ({ page }) => {
  await page.goto('/');

  await expect(page.locator('[name="tenantId"]')).toHaveCount(0);
  await expect(page.locator('[name="requesterId"]')).toHaveCount(0);

  await expect(page.getByRole('button', {
    name: /^(approve|reject|deny)$/i,
  })).toHaveCount(0);
});
