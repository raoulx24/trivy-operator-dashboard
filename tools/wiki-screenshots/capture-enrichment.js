// Captures the screenshots of the "CVE Enrichment and End of Life" wiki page from the public demo (1920x1080).
// usage: node capture-enrichment.js <outDir>
const { chromium } = require('playwright-core');
const path = require('path');
const BASE = process.env.DEMO_URL || 'https://raoulx24.github.io/trivy-operator-dashboard-demo/#/';
const out = process.argv[2] || '.';

(async () => {
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
  await page.goto(BASE + 'vulnerability-reports-detailed', { waitUntil: 'networkidle' });
  await page.waitForTimeout(3000);
  await page.getByText(/^EPSS/).first().click();
  await page.waitForTimeout(1500);
  await page.screenshot({ path: path.join(out, 'cve-enrichment-dialog.png') });
  await page.keyboard.press('Escape');
  await page.waitForTimeout(500);
  await page.getByText(/^CVSS/).first().click();
  await page.waitForTimeout(3000);
  await page.screenshot({ path: path.join(out, 'cve-details-dialog.png') });
  await browser.close();
})().catch((e) => { console.error(e); process.exit(1); });
