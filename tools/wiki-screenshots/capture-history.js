// Captures the screenshots of the "History" wiki page from the public demo.
// The page is wide (a 1260 px table), so the page shot is 1440x810; the dialogs are 1024x768.
// usage: node capture-history.js <outDir>
const { chromium } = require('playwright-core');
const path = require('path');
const BASE = process.env.DEMO_URL || 'https://raoulx24.github.io/trivy-operator-dashboard-demo/#/';
const out = process.argv[2] || '.';

(async () => {
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const wide = await browser.newPage({ viewport: { width: 1440, height: 810 } });
  await wide.goto(BASE + 'vulnerability-reports-history', { waitUntil: 'networkidle' });
  await wide.waitForTimeout(3000);
  await wide.locator('.trivy-half tbody tr').nth(2).click();
  await wide.waitForTimeout(1000);
  await wide.screenshot({ path: path.join(out, 'history-page.png') });
  await wide.getByText('Status').first().click().catch(() => {});
  await wide.waitForTimeout(500);
  await wide.screenshot({ path: path.join(out, 'history-toolbar.png'), clip: { x: 0, y: 0, width: 1440, height: 400 } });

  const page = await browser.newPage({ viewport: { width: 1024, height: 768 } });
  await page.goto(BASE + 'vulnerability-reports-history', { waitUntil: 'networkidle' });
  await page.waitForTimeout(3000);
  await page.locator('.trivy-half tbody tr').nth(2).click();
  await page.waitForTimeout(800);
  await page.getByText('Image deltas...').first().click();
  await page.waitForTimeout(2000);
  await page.screenshot({ path: path.join(out, 'history-deltas.png') });
  await browser.close();
})().catch((e) => { console.error(e); process.exit(1); });
