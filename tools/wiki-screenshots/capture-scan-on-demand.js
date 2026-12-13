// Captures the screenshots of the "Scan On Demand" wiki page from the public demo (1440x810).
// usage: node capture-scan-on-demand.js <outDir>
const { chromium } = require('playwright-core');
const path = require('path');
const BASE = process.env.DEMO_URL || 'https://raoulx24.github.io/trivy-operator-dashboard-demo/#/';
const out = process.argv[2] || '.';

(async () => {
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const page = await browser.newPage({ viewport: { width: 1440, height: 810 } });
  await page.goto(BASE + 'scan-on-demand', { waitUntil: 'networkidle' });
  await page.waitForTimeout(3000);
  await page.screenshot({ path: path.join(out, 'scan-on-demand-page.png') });
  await page.locator('tbody tr').first().locator('button, .pi').first().click().catch(() => {});
  await page.waitForTimeout(3000);
  await page.screenshot({ path: path.join(out, 'scan-on-demand-result.png') });
  await browser.close();
})().catch((e) => { console.error(e); process.exit(1); });
