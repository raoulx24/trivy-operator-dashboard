// Captures the Home page and the Settings page (with some saved table states) from the public demo, at 1920x1080.
// usage: node capture-home-settings.js <outDir>
const { chromium } = require('playwright-core');
const path = require('path');
const BASE = process.env.DEMO_URL || 'https://raoulx24.github.io/trivy-operator-dashboard-demo/#/';
const out = process.argv[2] || '.';
(async () => {
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } });
  await page.goto(BASE, { waitUntil: 'networkidle' });
  await page.waitForTimeout(4000);
  await page.screenshot({ path: path.join(out, 'home-page.png') });
  // visit a few tables so that their states are saved, then open Settings
  for (const route of ['watcher-status', 'vulnerability-reports-detailed', 'image-updates']) {
    await page.goto(BASE + route, { waitUntil: 'networkidle' });
    await page.waitForTimeout(2500);
  }
  await page.goto(BASE + 'settings', { waitUntil: 'networkidle' });
  await page.waitForTimeout(2000);
  await page.screenshot({ path: path.join(out, 'settings-table-states.png') });
  await browser.close();
})().catch((e) => { console.error(e); process.exit(1); });
