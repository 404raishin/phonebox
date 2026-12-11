import { API, api, fmtTime, haptic, mediaHtml, mediaPosMs, t, tp } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';
import { holdDrag } from './basic.js';

// ---------------------------------------------------------------- Music player: Now playing, for one music app only
// The same card as Now playing, but it only reads and controls the chosen app's media session on the computer, so a
// video in the browser never takes it over. Add an app here, to PlayerApps.cs and to the widget's "app" choices.

const APPS = {
  spotify: {
    name: 'Spotify',
    icon: '<svg viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="11" fill="#1db954"/><path d="M6.4 9.1c3.8-1.1 8.1-.7 11.2 1.1M7 12.5c3.1-.8 6.4-.5 8.9 1M7.6 15.7c2.4-.6 4.9-.4 6.9.8" fill="none" stroke="#06210f" stroke-width="1.6" stroke-linecap="round"/></svg>',
  },
};
const HOLD_STATE_MS = 1500; // after a tap, the app needs a moment before it reports the new state

W['music-player'] = {
  needs: ['tick', 'fast'],
  create(box, { o }) {
    const app = APPS[o.app] ? o.app : 'spotify';
    const { name, icon } = APPS[app];
    box.innerHTML = mediaHtml();
    box.classList.add('w-media', 'idle');
    box.classList.toggle('media-centered', o.align === 'center');
    box.classList.toggle('media-artwork-fit', o.artworkFit === 'fit');
    const q = (s) => box.querySelector(s);
    const img = q('.art'), bar = q('.bar'), vol = q('.volr');
    q('.m-swap').remove();
    q('.m-source-icon').innerHTML = icon;
    q('.m-app-name').textContent = name;
    if (o.volume === false) q('.vol').style.display = 'none';

    let media = null, audio = null, problem = '', artId = 0;
    let holdUntil = 0, volumeUntil = 0, volumeTimer = 0, scrub = null;

    img.addEventListener('load', () => img.classList.add('on'));
    img.addEventListener('error', () => img.classList.remove('on'));

    const paintPosition = (ms) => {
      const pct = media?.durMs > 0 ? (ms / media.durMs) * 100 : 0;
      q('.fill').style.width = pct + '%';
      q('.m-pos').textContent = q('.scrub-tip').textContent = fmtTime(ms);
      bar.style.setProperty('--tip', pct + '%');
      bar.setAttribute('aria-valuenow', Math.round(ms / 1000));
    };
    const paintVolume = (v) => { vol.value = v; vol.style.setProperty('--p', v + '%'); q('.vol-val').textContent = v; };

    const render = () => {
      const m = media;
      box.classList.toggle('idle', !m);
      box.classList.toggle('playing', !!m?.playing);
      box.classList.toggle('no-length', !!m && !(m.durMs > 0));
      q('.m-title').textContent = m ? m.title || tp('Unknown track') : t('w.nothingPlaying');
      q('.m-artist').textContent = m ? [m.artist, m.album].filter(Boolean).join(' · ') || '—' : problem || `Play something in ${name} on the computer`;
      q('.m-dur').textContent = fmtTime(m?.durMs || 0);
      bar.setAttribute('aria-valuemax', Math.round((m?.durMs || 0) / 1000));
      bar.setAttribute('aria-disabled', String(!(m?.durMs > 0 && m.canSeek)));
      box.querySelectorAll('[data-media]').forEach((b) => { b.disabled = !m; });
      vol.disabled = q('.mute').disabled = !audio;
      box.classList.toggle('volume-unavailable', !audio);
      box.classList.toggle('muted-on', !!audio?.muted);
      if (Date.now() > volumeUntil) {
        if (audio) paintVolume(audio.volume);
        else q('.vol-val').textContent = 'n/a';
      }
      if ((m?.artId || 0) !== artId) {
        artId = m?.artId || 0;
        if (artId) img.src = `${API}/art?player=1&id=${artId}`;
        else img.classList.remove('on');
      }
      if (scrub === null) paintPosition(m ? mediaPosMs(m) : 0);
    };

    const load = () => api(`/player?app=${app}`, 'GET', 5000).then((r) => {
      problem = '';
      audio = r.audio || null;
      const next = r.media ? { ...r.media, at: performance.now() - Math.min(Math.max(r.media.ageMs || 0, 0), 5000) } : null;
      // a reading taken before the tap reached the app must not switch the card back
      if (next && media && Date.now() < holdUntil) Object.assign(next, { playing: media.playing, posMs: media.posMs, at: media.at });
      media = next;
      render();
    }, (e) => {
      media = audio = null;
      // 404: a widget not saved yet (the settings' preview), or a computer program without this widget
      problem = e?.status === 404 ? 'Save the page, with this fork\'s PC program running' : '';
      render();
      return false;
    });
    const tick = every(1000, load, 3000);
    const send = (path) => api(`/player/${path}${path.includes('?') ? '&' : '?'}app=${app}`, 'POST').then(load).catch(() => { holdUntil = 0; });

    box.querySelectorAll('[data-media]').forEach((button) => button.addEventListener('click', () => {
      if (!media) return;
      haptic();
      const action = button.dataset.media;
      if (action === 'playpause') {
        media = { ...media, posMs: mediaPosMs(media), at: performance.now(), playing: !media.playing };
        holdUntil = Date.now() + HOLD_STATE_MS;
        render();
      } else holdUntil = 0;
      send(action);
    }));

    const msAt = (x) => {
      const r = bar.getBoundingClientRect();
      return Math.round(Math.min(1, Math.max(0, (x - r.left) / r.width)) * media.durMs);
    };
    const endScrub = (commit) => {
      const ms = scrub;
      scrub = null;
      bar.classList.remove('scrubbing');
      if (!commit || ms === null || !media) return;
      haptic();
      media = { ...media, posMs: ms, at: performance.now() };
      holdUntil = Date.now() + HOLD_STATE_MS;
      send('seek?ms=' + ms);
    };
    const dropBar = holdDrag(bar, {
      start: (x) => {
        if (!(media?.durMs > 0 && media.canSeek)) return false;
        scrub = msAt(x);
        bar.classList.add('scrubbing');
        paintPosition(scrub);
      },
      move: (x) => { if (scrub !== null && media) paintPosition(scrub = msAt(x)); },
      end: () => endScrub(true),
      cancel: () => endScrub(false),
    });

    // the volume row is the app's own volume in the computer's mixer, never the computer's master volume
    const setVolume = (level) => {
      volumeUntil = Date.now() + 2000;
      paintVolume(level);
      clearTimeout(volumeTimer);
      volumeTimer = setTimeout(() => send('volume?level=' + level), 120);
    };
    vol.addEventListener('input', () => setVolume(Number(vol.value)));
    const volumeAt = (x) => {
      const r = vol.getBoundingClientRect(), thumb = 16;
      setVolume(Math.round(Math.min(1, Math.max(0, (x - r.left - thumb / 2) / Math.max(1, r.width - thumb))) * 100));
    };
    const dropVolume = holdDrag(q('.vol-guard'), {
      instant: true,
      start: (x) => { if (!audio) return false; volumeAt(x); },
      move: volumeAt,
      end: () => {},
      cancel: () => {},
    });
    q('.mute').addEventListener('click', () => { haptic(); volumeUntil = 0; send('volume?op=mute'); });

    render();
    return {
      update(kind) {
        if (kind === 'fast' && media && scrub === null) paintPosition(mediaPosMs(media));
        tick();
      },
      destroy() { dropBar(); dropVolume(); clearTimeout(volumeTimer); },
    };
  },
};
