import { expect, test } from '@playwright/test';

test('register, log in, open an account and see it', async ({ page }) => {
  const email = `e2e-${String(Date.now())}@example.test`;
  const password = `pw-${crypto.randomUUID()}`;
  const accountName = `Savings ${String(Date.now())}`;

  await page.goto('/');
  await page.getByLabel('Email').fill(email);
  await page.getByLabel(/^Password/).fill(password);
  await page.getByRole('button', { name: 'Create account and log in' }).click();

  await expect(page.getByText(`Signed in as ${email}`)).toBeVisible();

  await page.getByLabel('Account name').fill(accountName);
  await page.getByLabel('Initial deposit').fill('25.50');
  await page.getByRole('button', { name: 'Open account' }).click();

  await expect(page.getByRole('list', { name: 'Accounts' })).toContainText(`${accountName}: 25.50`);

  // The session cookie is invisible to page JavaScript.
  expect(await page.evaluate(() => document.cookie)).not.toContain('app-session');
});
