import { expect, test, type Page } from '@playwright/test';
import { randomUUID } from 'node:crypto';

function snapshot(id: string, status = 'Running') {
  return {
    id,
    requesterId: 'local-developer',
    tenantId: 'local-development',
    request: 'Controlled browser polling fixture',
    status,
    createdAtUtc: '2026-11-30T12:00:00Z',
    updatedAtUtc: '2026-11-30T12:00:00Z',
    failureReason: null,
    steps: [],
  };
}

async function inspect(page: Page, id: string): Promise<void> {
  await page.getByLabel('Workflow UUID').fill(id);
  await page.getByRole('button', { name: 'Inspect / refresh' }).click();
}

test('creates a real workflow through the browser and verifies persistence', async ({
  page,
  request,
}, testInfo) => {
  const marker = `e92-browser-creation-${randomUUID()}`;

  await page.goto('/');

  await page.getByLabel('Workflow request').fill(marker);

  const responsePromise = page.waitForResponse(response =>
    /\/api\/workflows\/?$/.test(response.url())
      && response.request().method() === 'POST',
  );

  await page.getByRole('button', { name: 'Create workflow' }).click();

  const response = await responsePromise;

  expect(response.ok()).toBe(true);

  const created = await response.json();

  expect(created.id).toMatch(/^[0-9a-f-]{36}$/i);
  expect(created.status).toBe('Created');
  expect(created.request).toBe(marker);
  expect(created.tenantId).toBe('local-development');
  expect(created.requesterId).toBe('local-developer');

  await testInfo.attach('created-workflow', {
    body: JSON.stringify(created),
    contentType: 'application/json',
  });

  await expect(page.getByText(created.id, { exact: true })).toBeVisible();

  const persisted = await request.get(`/api/workflows/${created.id}`);

  expect(persisted.status()).toBe(200);

  const body = await persisted.json();

  expect(body.id).toBe(created.id);
  expect(body.request).toBe(marker);

  await page.getByRole('button', { name: 'Stop monitoring' }).click();
});

test('automatically stops polling after a terminal response', async ({ page }) => {
  const id = randomUUID();
  let requests = 0;

  await page.route(`**/api/workflows/${id}`, async route => {
    requests++;

    await route.fulfill({
      json: snapshot(id, requests === 1 ? 'Running' : 'Completed'),
    });
  });

  await page.goto('/');
  await inspect(page, id);

  await expect(page.getByText('Running', { exact: true })).toBeVisible();

  await expect(page.getByText('Completed', { exact: true })).toBeVisible({
    timeout: 12000,
  });

  await expect(page.getByText('Monitoring stopped', {
    exact: true,
  })).toBeVisible();

  expect(requests).toBe(2);

  await page.waitForTimeout(6000);

  expect(requests).toBe(2);
});

test('does not overlap polling requests when a response is slow', async ({ page }) => {
  const id = randomUUID();
  let requests = 0;
  let active = 0;
  let maximumActive = 0;

  await page.route(`**/api/workflows/${id}`, async route => {
    requests++;
    active++;
    maximumActive = Math.max(maximumActive, active);

    const sequence = requests;

    try {
      if (sequence === 1) {
        await new Promise(resolve => setTimeout(resolve, 6500));
      }

      await route.fulfill({
        json: snapshot(id, sequence === 1 ? 'Running' : 'Completed'),
      });
    } finally {
      active--;
    }
  });

  await page.goto('/');
  await inspect(page, id);

  await expect(page.getByText('Completed', { exact: true })).toBeVisible({
    timeout: 20000,
  });

  expect(requests).toBe(2);
  expect(maximumActive).toBe(1);

  await expect(page.getByText('Monitoring stopped', {
    exact: true,
  })).toBeVisible();
});

test('cancels the previous selection and prevents stale response replacement', async ({
  page,
}) => {
  const first = randomUUID();
  const second = randomUUID();

  let firstRequests = 0;
  let secondRequests = 0;

  let releaseFirst!: () => void;

  const delayed = new Promise<void>(resolve => {
    releaseFirst = resolve;
  });

  await page.route(`**/api/workflows/${first}`, async route => {
    firstRequests++;

    await delayed;

    // The browser may already have cancelled this request.
    await route.fulfill({
      json: snapshot(first),
    }).catch(() => undefined);
  });

  await page.route(`**/api/workflows/${second}`, async route => {
    secondRequests++;

    await route.fulfill({
      json: snapshot(second, 'Completed'),
    });
  });

  try {
    await page.goto('/');
    await inspect(page, first);

    await expect.poll(() => firstRequests).toBe(1);

    await inspect(page, second);

    await expect(page.getByText(second, { exact: true })).toBeVisible();
    await expect(page.getByText('Completed', { exact: true })).toBeVisible();

    releaseFirst();

    await page.waitForTimeout(6000);

    await expect(page.getByText(second, { exact: true })).toBeVisible();
    await expect(page.getByText(first, { exact: true })).toHaveCount(0);

    expect(firstRequests).toBe(1);
    expect(secondRequests).toBe(1);
  } finally {
    releaseFirst();
  }
});

test('prevents duplicate creation submissions while a request is pending', async ({
  page,
}) => {
  const id = randomUUID();
  let submissions = 0;

  let release!: () => void;

  const delayed = new Promise<void>(resolve => {
    release = resolve;
  });

  await page.route(/\/api\/workflows\/?$/, async route => {
    if (route.request().method() !== 'POST') {
      await route.continue();
      return;
    }

    submissions++;

    await delayed;

    await route.fulfill({
      status: 201,
      json: snapshot(id, 'Completed'),
    });
  });

  try {
    await page.goto('/');
    await page.getByLabel('Workflow request').fill('Duplicate submission fixture');

    const button = page.getByRole('button', { name: 'Create workflow' });

    await button.click();

    await expect.poll(() => submissions).toBe(1);

    await expect(page.getByRole('button', {
      name: 'Creating...',
    })).toBeDisabled();

    // Dispatch a second submit event directly to verify the component guard,
    // rather than relying exclusively on the disabled button.
    await page.locator('form').first().evaluate(form => {
      form.dispatchEvent(new Event('submit', {
        bubbles: true,
        cancelable: true,
      }));
    });

    expect(submissions).toBe(1);

    release();

    await expect(page.getByText(id, { exact: true })).toBeVisible();

    expect(submissions).toBe(1);
  } finally {
    release();
  }
});
