// Captures the screenshots of the "Image Updates" wiki page from the public demo (the page is wide: 1440x810).
// usage: node capture-image-updates.js <outDir>
const { chromium } = require('playwright-core');
const path = require('path');
const BASE = process.env.DEMO_URL || 'https://raoulx24.github.io/trivy-operator-dashboard-demo/#/';
const out = process.argv[2] || '.';

(async () => {
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const page = await browser.newPage({ viewport: { width: 1440, height: 810 } });
  await page.goto(BASE + 'image-updates', { waitUntil: 'networkidle' });
  await page.waitForTimeout(3000);
  await page.screenshot({ path: path.join(out, 'image-updates-page.png') });
  await page.locator('tbody tr').nth(5).click();
  await page.waitForTimeout(2500);
  await page.screenshot({ path: path.join(out, 'image-updates-tag-history.png') });
  await page.locator("tbody tr").nth(5).click();
  await page.locator("button:has(.pi-chevron-down)").first().click().catch(() => {});
  await page.waitForTimeout(800);
  await page.screenshot({ path: path.join(out, "image-updates-toolbar.png"), clip: { x: 0, y: 0, width: 1000, height: 200 } });
  await browser.close();
})().catch((e) => { console.error(e); process.exit(1); });
