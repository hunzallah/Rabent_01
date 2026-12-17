const { chromium } = require('C:/Users/RYZEN 5/AppData/Local/npm-cache/_npx/e41f203b7505f1fb/node_modules/playwright');
(async () => {
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  const page = await browser.newPage();
  await page.goto('http://localhost:5070/login');
  console.log(await page.title());
  await browser.close();
})().catch(e=>{ console.error(e.message); process.exit(1); });
