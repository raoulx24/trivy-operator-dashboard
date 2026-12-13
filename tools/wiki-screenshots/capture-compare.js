// Captures the screenshots of the "Comparing Reports" wiki page from the public demo (1024x768).
// usage: node capture-compare.js <outDir>
const { chromium } = require('playwright-core');
const path = require('path');
const BASE = process.env.DEMO_URL || 'https://raoulx24.github.io/trivy-operator-dashboard-demo/#/';
const out = process.argv[2] || '.';
const dialog = (p) => p.locator('.p-dialog').first();

(async () => {
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const page = await browser.newPage({ viewport: { width: 1024, height: 768 } });
  await page.goto(BASE + 'vulnerability-reports', { waitUntil: 'networkidle' });
  await page.waitForTimeout(2500);

  // the list and an image selected (the older dashboard build)
  await page.locator('.trivy-half tbody tr').filter({ hasText: 'trivy-operator-dashboard:1.9.0' }).first().click();
  await page.waitForTimeout(800);
  await page.screenshot({ path: path.join(out, 'compare-01-selected.png') });

  // image overview
  await page.getByText('Image overview').first().click();
  await page.waitForTimeout(2500);
  await page.screenshot({ path: path.join(out, 'image-overview.png') });
  await page.keyboard.press('Escape');
  await page.waitForTimeout(600);

  // compare with the newer build
  await page.getByText('Compare with...').first().click();
  await page.waitForTimeout(1500);
  await dialog(page).locator('.p-select').nth(2).click();
  await page.locator('.p-select-option').filter({ hasText: 'trivy' }).first().click();
  await page.waitForTimeout(300);
  await dialog(page).locator('.p-select').nth(3).click();
  await page.locator('.p-select-option').filter({ hasText: '2.0.0-beta.1-391' }).first().click();
  await page.waitForTimeout(1500);
  await page.screenshot({ path: path.join(out, 'compare-dialog.png') });
  await browser.close();
})().catch((e) => { console.error(e); process.exit(1); });
