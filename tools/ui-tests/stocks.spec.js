const { test, expect } = require('@playwright/test');

test('the stock watchlist and charts render and refresh', async ({ page }) => {
  await page.clock.install({ time: new Date('2026-01-01T12:00:00Z') });
  await page.addInitScript(() => {
    const config = JSON.stringify({
      display: { language: 'en' }, night: { enabled: false }, rules: [], shortcuts: [],
      pages: [{ id: 'markets', title: 'Markets', widgets: [
        { id: 'list', type: 'stocks', x: 0, y: 0, w: 4, h: 3 },
        { id: 'charts', type: 'stocks', x: 4, y: 0, w: 4, h: 3, options: { mode: 'chart', colours: 'green-up' } },
      ] }],
    });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  });
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.goto('/panel/');
  const charts = page.locator('.sk-grid');
  await expect(charts.locator('.sk-tile svg')).toHaveCount(2);
  await expect(charts.locator('.chg').first()).toHaveText('▲ 0.51%');
  await expect(charts.locator('.chg').first()).toHaveCSS('color', 'rgb(74, 222, 128)');
  await expect(page.locator('.fx-list')).toContainText('Shanghai Composite');
  await expect(page.locator('.fx-list')).toContainText('TENCENT');
  await expect(page.locator('.fx-list')).not.toContainText('腾讯控股');
  await expect(page.locator('.fx-list .sk-value').first()).toHaveText('3,375.21');
  const minutePrices = await page.evaluate(async () => {
    const demo = code => fetch('/api/stocks/minutes?code=' + code).then(r => r.json());
    const [shanghai, tencent] = await Promise.all([demo('sh000001'), demo('hk00700')]);
    return [shanghai.points.at(-1)[1], tencent.points.at(-1)[1]];
  });
  expect(minutePrices).toEqual([3375.21, 410.8]);
  await page.evaluate(() => {
    const fetchDemo = window.fetch;
    window.minuteRequests = 0;
    window.fetch = (input, ...rest) => {
      if (String(input).includes('/api/stocks/minutes?')) {
        window.minuteRequests++;
        if (window.minuteFailure) return Promise.resolve(Response.json({ error: 'unavailable' }, { status: 404 }));
      }
      if (String(input).endsWith('/api/stocks')) {
        if (window.stockFailure === 'offline') return Promise.reject(new TypeError('offline'));
        return Promise.resolve(Response.json({ quotes: [
          { code: 'sh000001', name: 'Shanghai Composite', price: 3377, changePct: 0.8 },
          { code: 'hk00700', name: '腾讯控股', englishName: 'TENCENT', price: 410.8, changePct: -0.29 },
        ], error: window.stockFailure === 'partial' ? 'incomplete quotes' : null }));
      }
      return fetchDemo(input, ...rest);
    };
  });
  await page.clock.fastForward(61_000);
  await expect(charts.locator('.chg').first()).toHaveText('▲ 0.80%');
  await expect.poll(() => page.evaluate(() => window.minuteRequests)).toBe(4); // the list draws lines too

  const listStatus = page.locator('.w-stocks .w-title .w-sub');
  const staleTiles = charts.locator('.sk-tile.stale');
  const stale = 'Some data may be stale';
  await page.evaluate(() => { window.stockFailure = 'partial'; });
  await page.clock.fastForward(61_000);
  await expect(listStatus).toHaveText(stale);
  await expect(staleTiles).toHaveCount(2);
  await expect(charts.locator('.sk-tile svg')).toHaveCount(2);
  await page.evaluate(() => { window.stockFailure = null; window.minuteFailure = true; });
  await page.clock.fastForward(61_000);
  await expect(listStatus).not.toHaveText(stale);
  await expect(staleTiles).toHaveCount(2);
  await page.evaluate(() => { window.minuteFailure = false; });
  await page.clock.fastForward(61_000);
  await expect(staleTiles).toHaveCount(0);
  await page.evaluate(() => { window.stockFailure = 'offline'; });
  await page.clock.fastForward(61_000);
  await expect(listStatus).toHaveText(stale);
  await expect(staleTiles).toHaveCount(2);
  await expect(page.locator('.fx-list')).toContainText('Shanghai Composite');
  expect(errors).toEqual([]);
});

test('US charts read the full session from the exchange-suffixed symbol', async ({ page }) => {
  await page.addInitScript(() => {
    const config = JSON.stringify({
      display: { language: 'en' }, night: { enabled: false }, rules: [], shortcuts: [],
      pages: [{ id: 'markets', title: 'Markets', widgets: [{ id: 'list', type: 'stocks', x: 0, y: 0, w: 4, h: 3 }] }],
    });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  });
  const cors = { 'access-control-allow-origin': '*' };
  await page.route('https://qt.gtimg.cn/**', route => route.fulfill({ headers: cors, body: 'v_usAAPL="200~Apple~AAPL.OQ~101~100";' }));
  let asked = '';
  await page.route('https://web.ifzq.gtimg.cn/**', route => {
    asked = route.request().url();
    return route.fulfill({ headers: cors, json: { data: { 'usAAPL.OQ': { data: { data: ['0930 100 1', '0931 101 2'] } } } } });
  });
  await page.goto('/panel/');
  await page.evaluate(() => {
    const fetchDemo = window.fetch;
    window.fetch = (input, ...rest) => String(input).endsWith('/api/stocks')
      ? Promise.resolve(Response.json({ quotes: [{ code: 'usaapl', name: 'Apple', price: 101, prevClose: 100, changePct: 1 }] }))
      : fetchDemo(input, ...rest);
  });
  await expect(page.locator('.fx-list .sk-name')).toHaveText('AAPL', { timeout: 45_000 });
  await expect(page.locator('.fx-list .sk-line path')).toHaveCount(3);
  expect(asked).toContain('code=usAAPL.OQ');
});
