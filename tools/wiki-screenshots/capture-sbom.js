// Captures the screenshots of the "SBOM Reports" wiki page from the public demo (1024x768).
// usage: node capture-sbom.js <outDir>
const { chromium } = require('playwright-core');
const path = require('path');
const BASE = process.env.DEMO_URL || 'https://raoulx24.github.io/trivy-operator-dashboard-demo/#/';
const out = process.argv[2] || '.';

(async () => {
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const p = await browser.newPage({ viewport: { width: 1024, height: 768 } });
  await p.goto(BASE + 'sbom-reports', { waitUntil: 'networkidle' });
  await p.waitForTimeout(3000);

  // pick the image
  await p.locator('.tod-image-picker').click();
  await p.waitForTimeout(400);
  await p.screenshot({ path: path.join(out, 'sbom-image-picker.png') });
  await p.locator('.p-popover .p-select').nth(0).click();
  await p.locator('.p-select-option').filter({ hasText: 'trivy' }).first().click();
  await p.waitForTimeout(300);
  await p.locator('.p-popover .p-select').nth(1).click();
  await p.locator('.p-select-option').filter({ hasText: 'trivy-operator-dashboard:1.9.0' }).first().click();
  await p.waitForTimeout(2500);
  await p.keyboard.press('Escape');
  await p.mouse.click(600, 400);
  await p.waitForTimeout(500);

  // a package selected, the full graph
  await p.locator('app-trivy-table tbody tr').nth(2).click();
  await p.waitForTimeout(1200);
  await p.screenshot({ path: path.join(out, 'sbom-graph.png') });

  // the neighbours view
  await p.locator('.tod-select-button-xs .pi-list').click();
  await p.waitForTimeout(1200);
  await p.screenshot({ path: path.join(out, 'sbom-navigator.png') });

  // the Info dialog
  await p.getByText('Actions').first().click();
  await p.waitForTimeout(400);
  await p.getByRole('menuitem', { name: 'Info' }).click();
  await p.waitForTimeout(1500);
  await p.screenshot({ path: path.join(out, 'sbom-info.png') });
  await browser.close();
})().catch((e) => { console.error(e); process.exit(1); });
