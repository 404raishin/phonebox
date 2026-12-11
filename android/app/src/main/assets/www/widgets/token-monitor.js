import { api, h, haptic } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';
import { autoPage } from './auto-page.js';

// ---------------------------------------------------------------- Token Monitor: tokens, cost and AI limits
// The numbers come from the Token Monitor desktop app on the computer (TokenMonitor.cs reads its data file).
// Tapping Day / Month / Total switches the period.

const COLORS = { claude: '#cc7c5e', codex: '#49a3b0', antigravity: '#4285f4', opencode: '#c9d1da' };
const PERIODS = [['day', 'Day'], ['month', 'Month'], ['total', 'Total']];

const colorOf = (name) => COLORS[name] || (/claude/i.test(name) ? COLORS.claude : /gpt|codex/i.test(name) ? COLORS.codex
  : /gemini/i.test(name) ? COLORS.antigravity : 'var(--accent, #2dd4bf)');
const short = (n) => n >= 1e9 ? (n / 1e9).toFixed(1) + 'B' : n >= 1e6 ? (n / 1e6).toFixed(1) + 'M' : n >= 1e3 ? (n / 1e3).toFixed(1) + 'K' : String(n);

function until(iso) {
  const m = Math.max(0, Math.round((new Date(iso) - Date.now()) / 60000));
  if (m >= 1440) return `${Math.floor(m / 1440)}d ${Math.floor(m % 1440 / 60)}h`;
  return m >= 60 ? `${Math.floor(m / 60)}h ${m % 60}m` : `${m}m`;
}

function bar(percent) {
  const fill = h('i');
  fill.style.width = percent + '%';
  return h('div', 'tm-track', fill);
}

function provider(p) {
  const many = p.windows.length > 2;
  const windows = h('div', many ? 'tm-windows two' : 'tm-windows', ...p.windows.slice(0, 4).map((w) => {
    const label = many ? w.label.replace('Claude/GPT', 'GPT').replace('5-hour', '5h').replace('weekly', 'wk') : w.label;
    const value = w.money != null ? '$' + w.money.toFixed(2) : w.left + '%' + (many ? '' : ' left');
    return h('div', null, h('div', 'tm-line', h('span', null, label), h('b', null, value)),
      ...(w.money != null ? [] : [bar(w.left)]), ...(w.resetsAt ? [h('div', 'tm-reset', 'Reset ' + until(w.resetsAt))] : []));
  }));
  const tile = h('div', 'tm-tile', h('div', 'tm-head', h('span', 'tm-name', h('i'), p.name), ...(p.plan ? [h('span', 'tm-plan', p.plan)] : [])), windows);
  tile.style.setProperty('--q', colorOf(p.id));
  return tile;
}

W['token-monitor'] = {
  needs: ['tick'],
  create(box, { o }) {
    let summary = null, problem = 'Loading…', period = PERIODS.some(([id]) => id === o.period) ? o.period : 'day', lastKey = '';
    const root = h('div', 'tm' + (o.showLimits === false ? ' tm-no-limits' : ''));
    box.append(root);
    const scrollers = () => [root, ...root.querySelectorAll('.tm-list, .tm-limits')];
    const stopPaging = autoPage(box, scrollers, Number(o.rotateInterval ?? 8));
    const load = () => api('/tokenmonitor', 'GET', 8000).then(
      (r) => { summary = r.summary; problem = summary ? '' : 'Token Monitor has no data on this computer'; },
      // 404: a widget not saved yet (the settings' preview), or an agent without this widget
      (e) => { problem = e?.status === 404 ? 'Save the page to see Token Monitor' : 'Unavailable'; return false; });

    const usage = () => {
      const d = summary[period], age = Math.round((Date.now() - summary.at) / 60000);
      const seg = h('div', 'tm-seg', ...PERIODS.map(([id, name]) => {
        const b = h('button', id === period ? 'on' : null, name);
        b.type = 'button';
        b.addEventListener('click', () => { haptic(); period = id; render(); });
        return b;
      }));
      const max = d.models[0]?.tokens || 1;
      const rows = d.models.map((m) => {
        const row = h('div', 'tm-row', h('div', 'tm-line', h('span', null, m.name), h('span', null, short(m.tokens))), bar(Math.max(2, m.tokens / max * 100)));
        row.style.setProperty('--q', colorOf(m.name));
        return row;
      });
      return h('div', 'tm-tile tm-usage', h('div', 'tm-head', h('span', 'tm-title', age >= 5 ? `${age}m old` : 'Tokens'), seg),
        h('div', 'tm-big', d.tokens.toLocaleString('en-US')), h('div', 'tm-cost', '$' + d.cost.toFixed(2)),
        h('div', 'tm-list', ...(rows.length ? rows : [h('div', 'tm-cost', 'No usage in this period')])));
    };

    const render = () => {
      const key = JSON.stringify([summary, problem, period, Math.floor(Date.now() / 60000)]);
      if (key === lastKey) return;
      lastKey = key;
      if (!summary) { root.replaceChildren(h('div', 'empty', problem)); return; }
      const limits = o.showLimits === false ? [] : [h('div', 'tm-limits', ...summary.limits.map(provider))];
      // a redraw keeps the screenful each box was on
      const tops = scrollers().map((el) => el.scrollTop);
      root.replaceChildren(usage(), ...limits);
      scrollers().forEach((el, i) => { el.scrollTop = tops[i] || 0; });
    };
    const tick = every(30_000, async () => { const ok = await load(); render(); return ok; }, 10_000);
    return { update: () => { tick(); render(); }, destroy: stopPaging };
  },
};
