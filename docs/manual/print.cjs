// Prints an HTML file as PDF with Chromium: node print.cjs in.html out.pdf
// Fails when the content of a page runs into its footer.
const { chromium } = require('playwright');

(async () => {
  const [source, target] = process.argv.slice(2).map((p) => require('path').resolve(p));
  const browser = await chromium.launch();
  const page = await browser.newPage();
  await page.goto('file://' + source);
  await page.evaluate(() => document.fonts.ready);
  const free = await page.evaluate(() => [...document.querySelectorAll('.page:not(.cover)')].map((sheet) => {
    const foot = sheet.querySelector('footer').getBoundingClientRect().top;
    const last = Math.max(...[...sheet.children].filter((e) => e.tagName !== 'FOOTER').map((e) => e.getBoundingClientRect().bottom));
    return Math.round((foot - last) / 3.78);
  }));
  console.log('Free space above the footer, mm: ' + free.map((mm, i) => `${i + 2}:${mm}`).join(' '));
  await page.pdf({ path: target, preferCSSPageSize: true, printBackground: true, tagged: true, outline: true });
  await browser.close();
  if (free.some((mm) => mm < 2)) process.exitCode = 1;
})();
