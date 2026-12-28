// Takes the pictures of the exported reports: node reports.cjs FOLDER (one folder per language inside)
const { chromium } = require('playwright');
const path = require('path');

const heights = { 'report-dictionary': 560, 'report-pdos': 620, 'report-validation': 560, 'report-supplier': 900 };

(async () => {
  const folder = path.resolve(process.argv[2]);
  const browser = await chromium.launch();
  await Promise.all(['de', 'en'].flatMap((lang) => Object.entries(heights).map(async ([name, height]) => {
    const page = await browser.newPage({ viewport: { width: 1100, height }, deviceScaleFactor: 2 });
    await page.goto('file://' + path.join(folder, lang, name + '.html'));
    await page.screenshot({ path: path.join(folder, lang, name + '.png') });
  })));
  await browser.close();
})();
