import { $, API, I18n, LOCALE, PANEL_HEADERS, ago, api, h, haptic, icon, safeFetch, sizeCanvas, store, t, tick, toast, tp } from '../main.js';
import { W } from '../registry.js';
import { cached, every, fmtNum, fresh, lines, pctSpan, sparkLine } from './helpers.js';

// ---------------------------------------------------------------- the internet
W.hackernews = {
  needs: ['tick'],
  create(box) {
    const list = h('div', 'hn-list', h('div', 'empty', t('w.loading')));
    box.style.setProperty('--c', '#ff6600');
    box.append(h('div', 'w-title', 'Hacker News', h('span', 'w-sub', '')), list);
    const load = every(15 * 60_000, async () => {
      try {
        const key = 'hn';
        let data = store.get('nc:' + key, null);
        if (!data || Date.now() - data.at > 15 * 60_000) {
          const ids = (await cached('hn-ids', 'https://hacker-news.firebaseio.com/v0/topstories.json', 15 * 60_000)).slice(0, 15);
          const items = await Promise.all(ids.map((id) => safeFetch(`https://hacker-news.firebaseio.com/v0/item/${id}.json`).then((r) => r.json()).catch(() => null)));
          data = { at: Date.now(), data: items.filter(Boolean).map((i) => ({ t: i.title, u: i.url, s: i.score, c: i.descendants || 0 })) };
          store.set('nc:' + key, data);
        }
        box.querySelector('.w-sub').textContent = ago(data.at);
        const n = Math.max(1, Math.floor((box.clientHeight - 30) / 33));
        list.replaceChildren(...data.data.slice(0, n).map((s, i) => {
          let host = '';
          try { host = s.u ? new URL(s.u).hostname.replace(/^www\./, '') : 'news.ycombinator.com'; } catch (_) {}
          return h('div', 'hn-i', h('span', 'hn-r', i + 1), h('div', 'hn-b', h('div', 'hn-t', s.t), h('div', 'hn-m', `▲ ${s.s} · ${s.c} comments · ${host}`)));
        }));
      } catch (_) { if (!list.querySelector('.hn-i')) list.replaceChildren(h('div', 'empty', t('w.offline'))); return false; }
    });
    return { update: load };
  },
};

// Headlines from the RSS / Atom feeds set up on the PC. The agent fetches them (at most every 15 minutes); the
// phone gets titles, the feed's name and times, and opens an article on the PC by its id. The list scrolls, and an
// article opened from this phone loses its accent bar (the ids it opened are kept on the phone).
const FEEDS_READ = 'feeds-read', FEEDS_READ_MAX = 500, FEEDS_SHOWN = 60;
const feedsRead = () => new Set(store.get(FEEDS_READ, []));
const markFeedRead = (id) => {
  const ids = store.get(FEEDS_READ, []).filter((x) => x !== id);
  ids.push(id);
  store.set(FEEDS_READ, ids.slice(-FEEDS_READ_MAX));
};
W.feeds = {
  needs: ['tick'],
  create(box, { o }) {
    const only = String(o.feed || '').trim().toLowerCase();
    const onlyCat = String(o.category || '').trim().toLowerCase();
    const showSource = o.showSource !== false, showTime = o.showTime !== false;
    const lineCount = ['2', '3'].includes(String(o.lines)) ? +o.lines : 1;
    const list = h('div', 'fd-list', h('div', 'empty', t('w.loading')));
    if (lineCount > 1) { list.classList.add('wrap'); list.style.setProperty('--fl', lineCount); }
    const sub = h('span', 'w-sub', '');
    box.style.setProperty('--c', '#f59e0b');
    if (o.title !== '') box.append(h('div', 'w-title', o.title || tp('News'), sub));
    box.append(list);
    let data = null, lastKey = '', busy = null;
    const open = async (it) => {
      if (!it.openable || busy) return;
      // this widget's own option, not just whether some widget allows it (the agent checks the latter)
      if (o.open !== true || !data?.canOpen) { toast(t('w.feeds.openOff'), 'err'); return; }
      haptic();
      busy = it.id;
      // one deadline for the request and its body, so a stalled answer can't leave the widget refusing taps
      const ctl = new AbortController();
      const timer = setTimeout(() => ctl.abort(), 8000);
      try {
        const r = await fetch(`${API}/feeds/open?id=${encodeURIComponent(it.id)}`, { method: 'POST', cache: 'no-store', headers: PANEL_HEADERS, signal: ctl.signal });
        const j = await r.json().catch(() => ({}));
        if (r.ok) { toast(t('w.feeds.opening'), 'ok'); markFeedRead(it.id); lastKey = ''; render(); }
        else toast(j.error || t('w.feeds.openFailed'), 'err');
      } catch (_) { toast(t('panel.pcNoAnswer'), 'err'); }
      finally { clearTimeout(timer); busy = null; }
    };
    const render = () => {
      const items = (data?.items || []).filter((i) => {
        if (only && i.source.toLowerCase() !== only) return false;
        if (onlyCat && (i.category || '').toLowerCase() !== onlyCat) return false;
        return true;
      }).slice(0, FEEDS_SHOWN);
      const canOpen = o.open === true && !!data?.canOpen;
      const read = feedsRead();
      const key = JSON.stringify([!!data, canOpen, items.map((i) => i.id + (read.has(i.id) ? '.' : '')), data?.errors, Math.floor(Date.now() / 60_000)]);
      if (key === lastKey) return;
      lastKey = key;
      const err = (data?.errors || []).filter((e) => !only || e.toLowerCase().startsWith(only + ':'));
      sub.replaceChildren(...(err.length ? [icon('warn')] : []), data?.updated ? ago(data.updated) : '');
      sub.title = err.join('\n');
      if (!data) return;
      if (!items.length) {
        const filterName = o.category && o.feed ? `${o.category} · ${o.feed}` : (o.category || o.feed);
        list.replaceChildren(h('div', 'empty', err.length ? err[0] : data.updated && (data.items || []).length ? t('w.feeds.noneFrom', { name: filterName }) : t('w.feeds.addInSettings')));
        return;
      }
      // the list is rebuilt every minute (the ages): keep where it was scrolled to
      const top = list.scrollTop;
      list.replaceChildren(...items.map((it, n) => {
        const meta = [showSource ? it.source : '', showTime && it.published ? ago(it.published) : ''].filter(Boolean).join(' · ');
        const link = it.openable && canOpen;
        const row = h('div', 'fd-i' + (link ? ' link' + (read.has(it.id) ? ' read' : '') : ''), h('span', 'fd-r', n + 1), h('div', 'fd-b', h('div', 'fd-t', it.title), meta ? h('div', 'fd-m', meta) : null));
        row.onclick = () => open(it);
        return row;
      }));
      list.scrollTop = top;
      fit();
    };
    // show whole rows only (33px = a row and its gap); the list still scrolls
    const fit = () => {
      const room = box.clientHeight - list.offsetTop - 9;
      if (lineCount > 1 || room < 30) return;
      list.style.flex = 'none';
      list.style.height = `${Math.floor((room + 3) / 33) * 33 - 3}px`;
    };
    const load = every(60_000, async () => {
      try { data = await api('/feeds', 'GET', 5000); lastKey = ''; render(); }
      catch (_) { if (!data) list.replaceChildren(h('div', 'empty', t('w.offline'))); return false; }
    });
    return { update() { load(); render(); fit(); } };
  },
};

W.exchange = {
  needs: ['tick'],
  create(box, { o }) {
    const base = (o.base || 'EUR').toUpperCase();
    const syms = lines(o.symbols, ['TRY', 'USD', 'GBP']).map((s) => s.toUpperCase()).slice(0, 8);
    const list = h('div', 'fx-list', h('div', 'empty', t('w.loading')));
    box.append(h('div', 'w-title', `1 ${base}`, h('span', 'w-sub', '')), list);
    const load = every(60 * 60_000, async () => {
      try {
        const from = new Date(Date.now() - 31 * 864e5).toISOString().slice(0, 10);
        const d = await cached(`fx:${base}:${syms}`, `https://api.frankfurter.dev/v1/${from}..?base=${base}&symbols=${syms.join(',')}`, 60 * 60_000);
        const days = Object.keys(d.rates || {}).sort();
        if (!days.length) {
          box.querySelector('.w-sub').textContent = '';
          list.replaceChildren(h('div', 'empty', t('w.ratesUnavailable')));
          return false;
        }
        box.querySelector('.w-sub').textContent = tp('ECB · ') + days[days.length - 1];
        list.replaceChildren(...syms.map((s) => {
          const series = days.map((k) => d.rates[k]?.[s]).filter((v) => Number.isFinite(v) && v > 0);
          const last = series[series.length - 1], prev = series[series.length - 2];
          const change = prev === undefined ? h('span', 'chg', '—') : pctSpan(((last - prev) / prev) * 100);
          const c = h('canvas', 'fx-sp');
          const row = h('div', 'fx-i', h('b', null, s), h('span', 'fx-v', fmtNum(last)), change, c);
          requestAnimationFrame(() => sparkLine(c, series, last >= series[0] ? '#22c55e' : '#ef4444'));
          return row;
        }));
        return fresh(d);
      } catch (_) { list.replaceChildren(h('div', 'empty', t('w.ratesUnavailable'))); return false; }
    });
    return { update: load };
  },
};

W.crypto = {
  needs: ['tick'],
  create(box, { o }) {
    const coins = lines(o.coins, ['bitcoin', 'ethereum', 'solana']).map((s) => s.toLowerCase()).slice(0, 8);
    const cur = (o.currency || 'usd').toLowerCase();
    const list = h('div', 'fx-list', h('div', 'empty', t('w.loading')));
    box.append(h('div', 'w-title', tp('Crypto'), h('span', 'w-sub', cur.toUpperCase() + ' · 24 h · 7 d')), list);
    const load = every(5 * 60_000, async () => {
      try {
        const d = await cached(`cg:${cur}:${coins}`, `https://api.coingecko.com/api/v3/coins/markets?vs_currency=${cur}&ids=${coins.join(',')}&sparkline=true&price_change_percentage=24h`, 5 * 60_000);
        list.replaceChildren(...d.map((c) => {
          const cv = h('canvas', 'fx-sp');
          const series = c.sparkline_in_7d?.price || [];
          requestAnimationFrame(() => sparkLine(cv, series, (c.price_change_percentage_24h ?? 0) >= 0 ? '#22c55e' : '#ef4444'));
          return h('div', 'fx-i', h('b', null, (c.symbol || '').toUpperCase()), h('span', 'fx-v', fmtNum(c.current_price)), pctSpan(c.price_change_percentage_24h ?? 0), cv);
        }));
        return fresh(d);
      } catch (_) { list.replaceChildren(h('div', 'empty', t('w.pricesUnavailable'))); return false; }
    });
    return { update: load };
  },
};

const stockText = source => I18n?.tc(source) ?? source;
const stockName = q => ((I18n?.getLang?.() || 'en').startsWith('zh') ? q.name : q.englishName || q.name) || q.code;
import { autoPage } from './auto-page.js';

// US rows show the ticker; A-share and HK codes are only numbers, so those keep their name
const stockLabel = q => q.code.startsWith('us') ? q.code.slice(2).toUpperCase() : stockName(q);

const stockFeed = async url => {
  const ctl = new AbortController();
  const timer = setTimeout(() => ctl.abort(), 10_000);
  try {
    const res = await fetch(url, { cache: 'no-store', signal: ctl.signal });
    if (!res.ok) throw new Error('HTTP ' + res.status);
    return await res.arrayBuffer();
  } finally { clearTimeout(timer); }
};

// The agent asks the feed's minute endpoint for US symbols without their exchange and gets one point back, so the
// panel reads US minutes itself. The quote line names the exchange (AAPL.OQ, BE.N, VOO.AM).
const usSymbols = new Map(); // 'usaapl' -> 'AAPL.OQ'
async function usMinutes(code, allCodes) {
  if (!usSymbols.has(code)) {
    const query = allCodes.filter(c => c.startsWith('us')).map(c => 'us' + c.slice(2).toUpperCase()).join(',');
    const text = new TextDecoder('gb18030').decode(await stockFeed('https://qt.gtimg.cn/q=' + query));
    for (const m of text.matchAll(/v_(us\w+)="([^"]*)"/g)) usSymbols.set(m[1].toLowerCase(), m[2].split('~')[2]);
  }
  const full = usSymbols.get(code);
  if (!full) throw new Error('unknown symbol');
  const json = JSON.parse(new TextDecoder().decode(
    await stockFeed('https://web.ifzq.gtimg.cn/appstock/app/UsMinute/query?code=us' + encodeURIComponent(full))));
  return json.data['us' + full].data.data.map(row => row.split(' '));
}

// [minutes since the open, price] pairs and the length of the market's day
async function stockSeries(q, allCodes) {
  const minutes = s => Number(s.slice(0, 2)) * 60 + Number(s.slice(2));
  let rows, open, close;
  if (q.code.startsWith('us')) {
    rows = await usMinutes(q.code, allCodes);
    [open, close] = ['0930', '1600'];
  } else {
    const m = await api('/stocks/minutes?code=' + encodeURIComponent(q.code), 'GET', 8000);
    if (!Array.isArray(m.points)) throw new Error(m.error || 'no data');
    rows = m.points;
    [open, close] = q.code.startsWith('hk') ? ['0930', '1600'] : ['0915', '1530'];
  }
  const total = minutes(close) - minutes(open);
  const points = rows.map(([time, price]) => [minutes(String(time)) - minutes(open), Number(price)])
    .filter(([x, p]) => x >= 0 && x <= total && p > 0);
  return { points, total };
}

// US pre-market, post-market and overnight (24H) prices, from the agent. Null in regular hours, for other markets,
// with an agent that doesn't have them, or when the session has no trades yet: the row then shows the regular day.
const stockSessions = { pre: 'PRE', post: 'POST', night: '24H' };
async function stockExtended(q) {
  if (!q.code.startsWith('us')) return null;
  try {
    const e = await api('/stocks/extended?code=' + encodeURIComponent(q.code), 'GET', 15_000);
    const points = Array.isArray(e.points) ? e.points : [];
    if (!stockSessions[e.session] || !points.length) return null;
    const last = Number(points[points.length - 1][1]);
    // these feeds carry sub-penny prices: whole cents from $1 up, like the regular quote
    return { tag: stockSessions[e.session], price: last >= 1 ? Math.round(last * 100) / 100 : last, series: { points, total: e.total } };
  } catch (_) { return null; }
}

function stockChart(svg, { points, total }, prev, colour) {
  const shape = (attrs) => {
    const node = document.createElementNS('http://www.w3.org/2000/svg', 'path');
    for (const k in attrs) node.setAttribute(k, attrs[k]);
    return node;
  };
  if (points.length < 2) { svg.replaceChildren(); return; }
  const values = points.map(p => p[1]).concat(prev);
  const lo = Math.min(...values), span = (Math.max(...values) - lo) || 1;
  const y = p => (96 - (p - lo) / span * 92).toFixed(2);
  const line = points.map(([x, p], i) => (i ? 'L' : 'M') + x + ' ' + y(p)).join('');
  svg.setAttribute('viewBox', `0 0 ${total} 100`);
  svg.replaceChildren(
    shape({ d: `${line}L${points[points.length - 1][0]} ${y(prev)}L${points[0][0]} ${y(prev)}Z`, fill: colour, 'fill-opacity': '.16' }),
    shape({ d: `M0 ${y(prev)}H${total}`, fill: 'none', stroke: 'var(--muted)', 'stroke-opacity': '.6', 'stroke-dasharray': '3 3' }),
    shape({ d: line, fill: 'none', stroke: colour, 'stroke-width': '1.6', 'stroke-linejoin': 'round' }));
}

W.stocks = {
  needs: ['tick'],
  create(box, { o }) {
    const greenUp = o.colours === 'green-up';
    const upColour = greenUp ? '#4ade80' : '#f87171';
    const downColour = greenUp ? '#f87171' : '#4ade80';
    const colourOf = n => n > 0 ? upColour : n < 0 ? downColour : 'var(--muted)';
    const chartMode = (o.mode || 'list') === 'chart';
    // "2*4" = 2 rows, 4 columns; legacy "chartCount" = columns of one row
    const grid = /^\s*(\d+)\s*[*x×]\s*(\d+)\s*$/i.exec(String(o.chartGrid || ''));
    const rows = grid ? Math.min(5, Math.max(1, +grid[1])) : 1;
    const cols = grid ? Math.min(5, Math.max(1, +grid[2])) : Math.max(1, Math.min(4, Number(o.chartCount) || 2));

    const list = h('div', chartMode ? 'sk-grid' : 'fx-list', h('div', 'empty', t('w.loading')));
    const status = h('span', 'w-sub');
    status.setAttribute('aria-live', 'polite');
    if (chartMode) {
      box.classList.add('sk-charts');
      // rows × columns is what one screen holds: fewer columns on a narrow widget, and rows never squash below 70px; a short widget
      // shows one full-height row at a time (the style sheet)
      list.style.gridTemplateColumns = `repeat(auto-fill, minmax(max(104px, calc((100% - ${(cols - 1) * 8}px) / ${cols})), 1fr))`;
      list.style.setProperty('--sk-row', `max(70px, calc((100% - ${(rows - 1) * 8}px) / ${rows}))`);
      box.append(list);
    } else box.append(h('div', 'w-title', stockText('Stocks'), status), list);
    const stopPaging = autoPage(box, () => [list], Number(o.rotateInterval ?? 8));

    const price = new Intl.NumberFormat(LOCALE, { minimumFractionDigits: 2, maximumFractionDigits: 3 });
    let items = [], key = '';

    const build = q => {
      const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
      svg.setAttribute('preserveAspectRatio', 'none');
      svg.setAttribute('class', 'sk-line');
      const tag = h('small', 'sk-tag');
      const name = h('b', 'sk-name', h('span', 'sk-label', stockLabel(q)), tag), value = h('span', 'sk-value'), change = h('span', 'chg');
      const row = chartMode ? h('div', 'sk-tile card', svg, name, value, change) : h('div', 'fx-i sk-row', name, svg, value, change);
      return { row, svg, value, change, tag, shown: false };
    };

    const show = (item, value, pct, tag) => {
      item.value.textContent = price.format(value);
      item.change.textContent = (pct > 0 ? '▲ ' : pct < 0 ? '▼ ' : '') + Math.abs(pct).toFixed(2) + '%';
      item.change.style.color = colourOf(pct);
      item.tag.textContent = tag;
      item.shown = true;
    };

    const load = every(30_000, async () => {
      try {
        const d = await api('/stocks', 'GET', 6000);
        const quotes = (d.quotes || []).slice(0, 40);
        if (!quotes.length) {
          key = '';
          status.textContent = '';
          list.replaceChildren(h('div', 'empty', t('w.ratesUnavailable')));
          return false;
        }
        const codes = quotes.map(q => q.code);
        const nextKey = codes.join(',');
        if (nextKey !== key) {
          key = nextKey;
          items = quotes.map(build);
          list.replaceChildren(...items.map(item => item.row));
          // one name column for every row, so the lines start together: wider when a row shows a name, not a ticker
          // (set again below once the session tags are known)
          list.style.setProperty('--sk-name', codes.every(c => c.startsWith('us')) ? '3.9em' : '8em');
        }
        status.textContent = d.error ? stockText('Some data may be stale')
          : d.updated ? new Date(d.updated).toLocaleTimeString(LOCALE, { hour: '2-digit', minute: '2-digit' }) : '';
        await Promise.all(quotes.map(async (q, i) => {
          const item = items[i];
          // a new row shows the regular day at once; later rounds wait, so a row in extended hours doesn't flicker
          if (!item.shown) show(item, q.price, q.changePct || 0, '');
          try {
            const extended = await stockExtended(q);
            if (extended) {
              // outside regular hours the quote is the last close, which the change is measured from
              const pct = (extended.price / q.price - 1) * 100;
              show(item, extended.price, pct, extended.tag);
              stockChart(item.svg, extended.series, q.price, colourOf(pct));
            } else {
              show(item, q.price, q.changePct || 0, '');
              const series = await stockSeries(q, codes);
              const last = series.points.length ? series.points[series.points.length - 1][1] : q.price;
              const prev = q.prevClose > 0 ? q.prevClose : last;
              stockChart(item.svg, series, prev, colourOf(last - prev));
            }
            item.row.classList.toggle('stale', Boolean(d.error));
          } catch (_) {
            item.row.classList.add('stale'); // an old chart stays, dimmed
          }
        }));
        // the name column makes room for the session tag
        const names = codes.every(c => c.startsWith('us')) ? '3.9em' : '8em';
        list.style.setProperty('--sk-name', items.some(item => item.tag.textContent) ? `calc(${names} + 2.4em)` : names);
      } catch (_) {
        status.textContent = key ? stockText('Some data may be stale') : '';
        // chart mode has no title line: the dimmed tiles are its stale notice
        items.forEach(item => item.row.classList.add('stale'));
        if (!key) list.replaceChildren(h('div', 'empty', t('w.offline')));
        return false;
      }
    });
    return { update: load, destroy: stopPaging };
  },
};

// Guba (East Money stock forum): latest 10 posts for the stock configured
// on the computer; the agent fetches guba.eastmoney.com and answers /agent/guba.
W.guba = {
  needs: ['tick'],
  create(box, { o }) {
    const code = String(o.code || '002317').trim();
    if (!/^[0-9]{6}$/.test(code)) { box.append(h('div', 'empty', t('w.ratesUnavailable'))); return {}; }
    const count = Math.max(1, Math.min(15, Number(o.count) || 10));
    const list = h('div', 'gb-list', h('div', 'empty', t('w.loading')));
    list.style.cssText = 'flex:1;min-height:0;display:flex;flex-direction:column;justify-content:space-evenly;gap:2px;overflow:hidden';
    box.append(h('div', 'w-title', (I18n?.tc('Stock forum') ?? 'Stock forum') + ' · ' + code, h('span', 'w-sub', '')), list);
    let last = '';
    const load = every(300_000, async () => {
      try {
        const d = await api('/guba?code=' + code + '&count=' + count, 'GET', 8000);
        const posts = d.posts || [];
        if (!posts.length) { last = ''; list.replaceChildren(h('div', 'empty', t('w.offline'))); return false; }
        const updated = d.updated ? new Date(d.updated).toLocaleTimeString(LOCALE, { hour: '2-digit', minute: '2-digit' }) : '';
        box.querySelector('.w-sub').textContent = d.error === 'stale' ? [updated, t('w.offline')].filter(Boolean).join(' · ') : updated;
        const key = JSON.stringify(posts);
        if (key === last) return;
        last = key;
        list.replaceChildren(...posts.map((p) => {
          const row = h('div', 'gb-i');
          row.style.cssText = 'display:flex;flex-direction:column;min-height:0;overflow:hidden';
          // one summary line: title (whole row clickable in a real browser; here just text)
          const title = h('div', 'gb-t', String(p.title || '').slice(0, 40));
          title.style.cssText = 'font-size:12px;line-height:1.25;overflow:hidden;text-overflow:ellipsis;white-space:nowrap';
          const meta = h('div', 'gb-m');
          meta.style.cssText = 'font-size:10px;color:var(--muted);display:flex;gap:8px';
          const when = String(p.time || '').slice(5, 16); // "11-23 22:35"
          meta.append(h('span', null, String(p.author || '').slice(0, 10)), h('span', null, when),
            h('span', null, (I18n?.tc('Reads') ?? 'Reads') + ' ' + (p.reads || 0)), h('span', null, (I18n?.tc('Comments') ?? 'Comments') + ' ' + (p.comments || 0)));
          row.append(title, meta);
          return row;
        }));
      } catch (_) { if (!last) list.replaceChildren(h('div', 'empty', t('w.offline'))); return false; }
    });
    return { update: load };
  },
};

W.image = {
  needs: ['tick'],
  create(box, { o }) {
    const url = String(o.url || '');
    const img = h('img', 'im-img');
    img.alt = '';
    img.style.objectFit = o.fit === 'contain' ? 'contain' : 'cover';
    box.append(img);
    if (o.caption) box.append(h('div', 'im-cap', o.caption));
    if (!/^https?:\/\//i.test(url)) { box.replaceChildren(h('div', 'empty', t('w.setImageUrl'))); return {}; }
    img.onerror = () => box.classList.add('err');
    img.onload = () => box.classList.remove('err');
    const mins = Number(o.minutes) || 0;
    const load = every(mins > 0 ? mins * 60_000 : 1e12, () => { img.src = mins > 0 ? url + (url.includes('?') ? '&' : '?') + '_t=' + Date.now() : url; });
    return { update: load };
  },
};
