// Captures the screenshots of the "Watchers, Alerts and Settings" wiki page from the public demo.
// All shots are 1920x1080 (FHD). The demo has no alerts, so there is no alerts shot.
// usage: node capture-ops.js <outDir>
const { chromium } = require('playwright-core');
const path = require('path');
const BASE = process.env.DEMO_URL || 'https://raoulx24.github.io/trivy-operator-dashboard-demo/#/';
const out = process.argv[2] || '.';
(async () => {
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const shots = [['watcher-status', 'watcher-status-page', { width: 1920, height: 1080 }], ['settings', 'settings-page', { width: 1920, height: 1080 }]];
  for (const [route, file, viewport] of shots) {
    const page = await browser.newPage({ viewport });
    await page.goto(BASE + route, { waitUntil: 'networkidle' });
    await page.waitForTimeout(2500);
    await page.screenshot({ path: path.join(out, file + '.png') });
    await page.close();
  }
  await browser.close();
})().catch((e) => { console.error(e); process.exit(1); });
