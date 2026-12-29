/* WinPanel, pannello web: riceve dal PC (WebSocket) layout, stato, media, statistiche, notifiche e Claude
 * e manda indietro le pressioni dei pulsanti, come il pannello. */
'use strict';

const $ = (s, r = document) => r.querySelector(s);
const el = (tag, cls, txt) => {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (txt != null) e.textContent = txt;
  return e;
};
const svg = (d, fill) => `<svg viewBox="0 0 24 24"${fill ? ' class="fill"' : ''}>${d}</svg>`;
const ICONS = {
  prev: svg('<path d="M6 5v14M19 5L9 12l10 7z"/>', true),
  next: svg('<path d="M18 5v14M5 5l10 7-10 7z"/>', true),
  play: svg('<path d="M7 4.5v15L19.5 12z"/>', true),
  pause: svg('<path d="M7 4h3.5v16H7zM13.5 4H17v16h-3.5z"/>', true),
  vol: svg('<path d="M4 9v6h4l5 4V5L8 9z"/><path d="M16.5 8.5a5 5 0 010 7M19 6a8.5 8.5 0 010 12"/>'),
  mute: svg('<path d="M4 9v6h4l5 4V5L8 9z"/><path d="M17 9l5 6M22 9l-5 6"/>'),
  mic: svg('<rect x="9" y="3" width="6" height="11" rx="3"/><path d="M5.5 11a6.5 6.5 0 0013 0M12 17.5V21"/>'),
  micOff: svg('<rect x="9" y="3" width="6" height="11" rx="3"/><path d="M5.5 11a6.5 6.5 0 0013 0M12 17.5V21M4 4l16 16"/>'),
  bell: svg('<path d="M6 16V11a6 6 0 0112 0v5l2 2H4z"/><path d="M10 20a2 2 0 004 0"/>'),
  ok: svg('<path d="M5 12.5l4.5 4.5L19 7.5"/>'),
  stop: svg('<rect x="7" y="7" width="10" height="10" rx="1.5"/>'),
  trash: svg('<path d="M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13"/>'),
};

// ------------------------------------------------------------------ preferenze e codice

const prefs = Object.assign({ theme: '', follow: true, vibe: true, autoFull: true, page: '' },
  JSON.parse(localStorage.getItem('wp.prefs') || '{}'));
const savePrefs = () => localStorage.setItem('wp.prefs', JSON.stringify(prefs));

let key = new URLSearchParams(location.search).get('k');
if (key) {
  localStorage.setItem('wp.key', key);
  history.replaceState(null, '', location.pathname);
} else key = localStorage.getItem('wp.key') || '';

// ------------------------------------------------------------------ lingua (italiano / inglese)

// prima del cfg: l'ultima lingua ricevuta dal PC, altrimenti quella del browser; poi quella dell'app sul PC (cfg.lang)
const normLang = (l) => (String(l || '').toLowerCase().startsWith('it') ? 'it' : 'en');
let LANG = normLang(localStorage.getItem('wp.lang') || navigator.language);
const T = (it, en) => (LANG === 'it' ? it : en);

/** Testi fissi di index.html: data-i18n (testo), data-i18n-html, data-i18n-title, data-i18n-aria, data-i18n-ph
 * contengono l'inglese; l'italiano originale viene conservato al primo passaggio. */
const I18N_ATTRS = [['i18n', 'text'], ['i18nHtml', 'html'], ['i18nTitle', 'title'], ['i18nAria', 'aria-label'], ['i18nPh', 'placeholder']];
function applyLang() {
  document.documentElement.lang = LANG;
  for (const [k, what] of I18N_ATTRS) {
    const attr = 'data-' + k.replace(/[A-Z]/g, (c) => '-' + c.toLowerCase());
    for (const e of document.querySelectorAll('[' + attr + ']')) {
      const itKey = k + 'It';
      const get = () => (what === 'text' ? e.textContent : what === 'html' ? e.innerHTML : e.getAttribute(what) || '');
      if (e.dataset[itKey] == null) e.dataset[itKey] = get();
      const v = LANG === 'it' ? e.dataset[itKey] : e.dataset[k];
      if (what === 'text') e.textContent = v;
      else if (what === 'html') e.innerHTML = v;
      else e.setAttribute(what, v);
    }
  }
}

function setLang(l) {
  l = normLang(l);
  localStorage.setItem('wp.lang', l);
  if (l === LANG) return false;
  LANG = l;
  applyLang();
  updateFullIcon(); updateFollowIcon(); updateInfo(); updateClock();
  return true;
}

// ------------------------------------------------------------------ stato

const S = {
  cfg: null, themes: {}, pages: [], cur: 0, state: {}, btns: {},
  media: null, mediaT0: 0, volume: { v: 0, mute: false, mic_mute: false }, dragVol: 0,
  stats: null, hist: { cpu: [], ram: [] }, claude: null, notifs: [], offset: 0, tz: null,
  ws: null, connected: false, retry: 0, views: {},
};

// ------------------------------------------------------------------ collegamento

async function connect() {
  if (!key) return showLogin();
  try {
    const r = await fetch('/api/check?k=' + encodeURIComponent(key), { cache: 'no-store' });
    if (r.status === 403) return showLogin(T('Codice non valido', 'Invalid code'));
  } catch (e) { return retry(); }
  const ws = new WebSocket(`${location.protocol === 'https:' ? 'wss' : 'ws'}://${location.host}/ws?k=${encodeURIComponent(key)}`);
  S.ws = ws;
  ws.onopen = () => { S.connected = true; S.retry = 0; setConn(); };
  ws.onmessage = (e) => { try { handle(JSON.parse(e.data)); } catch (err) { console.error(err); } };
  ws.onclose = () => { if (S.ws === ws) { S.connected = false; setConn(); retry(); } };
}

function retry() {
  const ms = Math.min(5000, 800 * ++S.retry);
  setTimeout(connect, ms);
}

let offTimer = 0;
function setConn() {
  $('#conn').classList.toggle('on', S.connected);
  clearTimeout(offTimer);
  if (S.connected) $('#offline').classList.add('hidden');
  else offTimer = setTimeout(() => $('#offline').classList.remove('hidden'), 2000);
  updateInfo();
}

function send(o) {
  if (S.ws && S.ws.readyState === 1) { S.ws.send(JSON.stringify(o)); return true; }
  toast(T('PC non collegato', 'PC not connected'));
  return false;
}

function showLogin(err) {
  $('#login').classList.remove('hidden');
  $('#keyErr').textContent = err || '';
  $('#keyInput').value = '';
}

$('#keyBtn').onclick = () => {
  key = $('#keyInput').value.trim();
  if (!key) return;
  localStorage.setItem('wp.key', key);
  $('#login').classList.add('hidden');
  connect();
};
$('#keyInput').addEventListener('keydown', (e) => { if (e.key === 'Enter') $('#keyBtn').click(); });

// ------------------------------------------------------------------ messaggi dal PC

function handle(m) {
  switch (m.t) {
    case 'cfg':
      S.cfg = m;
      if (m.lang) setLang(m.lang);   // le pagine vengono comunque ricostruite qui sotto
      S.themes = {};
      for (const t of m.themes || []) S.themes[t.id] = t;
      applyTheme();
      fillThemeSelect();
      buildPages(prefs.page || m.default_page);
      break;
    case 'state':
      for (const [id, st] of Object.entries(m.items || {})) {
        S.state[id] = Object.assign(S.state[id] || {}, st);
        (S.btns[id] || []).forEach((b) => applyState(b, S.state[id]));
      }
      break;
    case 'volume':
      S.volume = m;
      updateMedia();
      break;
    case 'media':
      S.media = m.title || m.app ? m : null;
      S.mediaT0 = Date.now();
      updateMedia();
      updateClock();
      break;
    case 'stats':
      S.stats = m;
      for (const k of ['cpu', 'ram']) {
        S.hist[k].push(m[k]);
        if (S.hist[k].length > 90) S.hist[k].shift();
      }
      updateStats();
      break;
    case 'notify':
      S.notifs = S.notifs.filter((n) => n.id !== m.id);
      S.notifs.unshift(m);
      if (S.notifs.length > 30) S.notifs.length = 30;
      updateNotifs();
      if (Date.now() / 1000 - (m.ts || 0) < 30 + Math.abs(S.offset / 1000)) toast(m.title || m.body, m.app);
      break;
    case 'notify_clear':
      S.notifs = m.id ? S.notifs.filter((n) => n.id !== m.id) : [];
      updateNotifs();
      break;
    case 'claude':
      S.claude = m;
      updateClaude();
      break;
    case 'time':
      S.offset = m.epoch * 1000 - Date.now();
      S.tz = m.tz;
      tick();
      break;
    case 'page':
      // dall'editor sul PC: sempre; dal programma in primo piano: solo se il dispositivo lo segue
      if (prefs.follow || m.src === 'editor') showPageId(m.id);
      break;
  }
}

// ------------------------------------------------------------------ temi

function applyTheme() {
  const t = S.themes[prefs.theme] || (S.cfg && S.themes[S.cfg.theme]) || Object.values(S.themes)[0];
  if (!t) return;
  const r = document.documentElement.style;
  for (const k of ['bg', 'bg2', 'surface', 'surface2', 'primary', 'accent', 'text', 'muted', 'ok', 'warn', 'err']) r.setProperty('--' + k, t[k]);
  r.setProperty('--radius', Math.round(t.radius * 1.15) + 'px');
  r.setProperty('--border', t.border + 'px');
  r.setProperty('--btn-border', t.border ? `color-mix(in srgb, ${t.text} 16%, ${t.surface})` : t.surface);
  document.body.classList.toggle('grad', !!t.grad);
  document.body.classList.toggle('light', !!t.light);
  $('meta[name=theme-color]').setAttribute('content', t.bg);
}

/** Griglia dei temi: il primo segue il tema scelto sul PC, gli altri valgono solo per questo dispositivo. */
function fillThemeSelect() {
  const g = $('#themeGrid');
  g.textContent = '';
  const pc = S.cfg && S.themes[S.cfg.theme];
  const cur = S.themes[prefs.theme] ? prefs.theme : '';
  const tile = (t, id, label, note) => {
    const b = el('button', 'th' + (id === cur ? ' cur' : ''));
    b.style.background = `linear-gradient(90deg, ${t.bg}, ${t.surface2})`;
    b.style.color = t.text;
    const d1 = el('i'); d1.style.background = t.primary;
    const d2 = el('i'); d2.style.background = t.accent;
    b.append(d1, d2);
    if (note) b.appendChild(el('small', null, note));
    b.appendChild(document.createTextNode(label));
    b.onclick = () => { prefs.theme = id; savePrefs(); applyTheme(); fillThemeSelect(); };
    g.appendChild(b);
  };
  if (pc) tile(pc, '', pc.name, T('Come sul PC', 'Same as PC'));
  for (const t of Object.values(S.themes)) tile(t, t.id, t.name);
}

function contrast(hex) {
  const n = parseInt(hex.slice(1, 7), 16);
  const l = (0.299 * (n >> 16) + 0.587 * ((n >> 8) & 255) + 0.114 * (n & 255)) / 255;
  return l > 0.6 ? '#111111' : '#ffffff';
}

// ------------------------------------------------------------------ pagine

function buildPages(wantId) {
  const host = $('#pages');
  host.textContent = '';
  S.btns = {};
  S.views = {};
  S.pages = (S.cfg && S.cfg.pages) || [];
  S.pages.forEach((p, i) => {
    const sec = el('section', 'page');
    sec.dataset.i = i;
    sec.style.touchAction = 'pan-y';
    host.appendChild(sec);
    p._el = sec;
    switch (p.type) {
      case 'grid':
        if (p.media) {
          // pagina di un lettore: brano in riproduzione sopra i pulsanti
          const wrap = el('div', 'mpage');
          wrap.append(buildStrip(), makeGrid(p, 0));
          sec.appendChild(wrap);
        } else sec.appendChild(makeGrid(p, 0));
        break;
      case 'media': buildMedia(sec); break;
      case 'stats': buildStats(sec); break;
      case 'notifications': buildNotifs(sec); break;
      case 'clock': buildClock(sec); break;
      case 'claude': buildClaude(sec, p); break;
    }
  });
  let i = S.pages.findIndex((p) => p.id === wantId);
  showIndex(i < 0 ? 0 : i, 0);
  updateMedia(); updateStats(); updateNotifs(); updateClaude(); updateClock(); fillPageList();
}

function showIndex(i, dir) {
  if (!S.pages.length) return;
  i = (i + S.pages.length) % S.pages.length;
  const old = S.pages[S.cur] && S.pages[S.cur]._el;
  if (old) old.classList.remove('show', 'back');
  S.cur = i;
  const p = S.pages[i];
  p._el.classList.toggle('back', dir < 0);
  p._el.classList.add('show');
  $('#titleText').textContent = p.name;
  const bar = $('#pager i');
  bar.style.width = 100 / S.pages.length + '%';
  bar.style.left = (100 * i) / S.pages.length + '%';
  prefs.page = p.id;
  savePrefs();
  fillPageList();
}

function showPageId(id) {
  const i = S.pages.findIndex((p) => p.id === id);
  if (i >= 0 && i !== S.cur) showIndex(i, i > S.cur ? 1 : -1);
}

const nextPage = () => showIndex(S.cur + 1, 1);
const prevPage = () => showIndex(S.cur - 1, -1);
$('#next').onclick = nextPage;
$('#prev').onclick = prevPage;

/** Griglia di pulsanti. In verticale su schermi stretti le pagine larghe si ridispongono su meno colonne. */
function makeGrid(p, forceRows) {
  const g = el('div', 'grid');
  let cols = Math.max(1, p.cols || 4), rows = forceRows || Math.max(1, p.rows || 3);
  const portrait = innerHeight > innerWidth;
  const flow = !forceRows && portrait && cols > rows && innerWidth < 900;
  const btns = (p.buttons || []).slice().sort((a, b) => a.pos - b.pos);
  if (flow) {
    const n = Math.min(cols, innerWidth < 520 ? 3 : 4);
    g.classList.add('flow');
    g.style.gridTemplateColumns = `repeat(${n}, 1fr)`;
    for (const b of btns) {
      const e = makeBtn(b, p.id);
      const w = Math.min(b.w || 1, n);
      if (w > 1) e.style.gridColumn = `span ${w}`;
      if ((b.h || 1) > 1) e.style.gridRow = `span ${b.h}`;
      g.appendChild(e);
    }
    return g;
  }
  g.style.gridTemplateColumns = `repeat(${cols}, 1fr)`;
  g.style.gridTemplateRows = `repeat(${rows}, 1fr)`;
  for (const b of btns) {
    const c = b.pos % cols, r = Math.floor(b.pos / cols);
    if (r >= rows) continue;
    const e = makeBtn(b, p.id);
    e.style.gridColumn = `${c + 1} / span ${Math.min(b.w || 1, cols - c)}`;
    e.style.gridRow = `${r + 1} / span ${Math.min(b.h || 1, rows - r)}`;
    g.appendChild(e);
  }
  return g;
}

function makeBtn(b, pageId) {
  const e = el('button', 'btn');
  e._def = b;
  e._page = pageId;
  if (b.color) {
    e.classList.add('colored');
    e.style.setProperty('--btn-bg', b.color);
    e.style.setProperty('--btn-border', b.color);
    e.style.color = contrast(b.color);
  }
  if (b.icon) {
    const ic = el('div', 'ic ' + (b.mask ? 'm' : 'c'));
    const url = `url("/icon/${encodeURIComponent(b.icon)}.png?k=${encodeURIComponent(key)}&s=144")`;
    if (b.mask) { ic.style.webkitMaskImage = url; ic.style.maskImage = url; } else ic.style.backgroundImage = url;
    e.appendChild(ic);
  } else e.classList.add('noicon');
  if (b.label || !b.icon) { e._lb = el('div', 'lb', b.label || ''); e.appendChild(e._lb); }
  e._sub = el('div', 'sub');
  e._sub.hidden = true;
  e.appendChild(e._sub);
  e.appendChild(el('i', 'dot'));
  e._badge = el('span', 'badge');
  e.appendChild(e._badge);
  (S.btns[b.id] = S.btns[b.id] || []).push(e);
  if (S.state[b.id]) applyState(e, S.state[b.id]);
  attachPress(e);
  return e;
}

function applyState(e, st) {
  if (typeof st.on === 'boolean') e.classList.toggle('on', st.on);
  if (typeof st.label === 'string' && e._lb) e._lb.textContent = st.label;
  if (typeof st.sub === 'string') { e._sub.textContent = st.sub; e._sub.hidden = !st.sub; }
  if (typeof st.badge === 'string') { e._badge.textContent = st.badge; e._badge.classList.toggle('show', !!st.badge); }
}

// ------------------------------------------------------------------ tocchi: pressione, pressione lunga, scorrimento

let press = null;

function attachPress(e) {
  e.addEventListener('pointerdown', (ev) => {
    if (ev.button > 0) return;
    press = { e, x: ev.clientX, y: ev.clientY, long: false };
    e.classList.add('down');
    press.timer = setTimeout(() => {
      if (!press || press.e !== e) return;
      press.long = true;
      e.classList.remove('down');
      if (!e._def.local) { vibe(30); send({ t: 'press', id: e._def.id, page: e._page, long: true }); }
    }, 550);
  });
  e.addEventListener('contextmenu', (ev) => ev.preventDefault());
}

function cancelPress() {
  if (!press) return;
  clearTimeout(press.timer);
  press.e.classList.remove('down');
  press = null;
}

addEventListener('pointermove', (ev) => {
  if (press && Math.hypot(ev.clientX - press.x, ev.clientY - press.y) > 14) cancelPress();
});
addEventListener('pointercancel', cancelPress);
addEventListener('pointerup', () => {
  if (!press) return;
  const p = press;
  clearTimeout(p.timer);
  p.e.classList.remove('down');
  press = null;
  if (p.long) return;
  vibe(12);
  const b = p.e._def;
  if (b.local) localAction(b.local);
  else send({ t: 'press', id: b.id, page: p.e._page });
});

let swipe = null;
$('#pages').addEventListener('pointerdown', (ev) => { swipe = { x: ev.clientX, y: ev.clientY, t: Date.now() }; });
addEventListener('pointerup', (ev) => {
  if (!swipe) return;
  const dx = ev.clientX - swipe.x, dy = ev.clientY - swipe.y, dt = Date.now() - swipe.t;
  swipe = null;
  if (Math.abs(dx) > 70 && Math.abs(dx) > 1.6 * Math.abs(dy) && dt < 900 && !ev.target.closest('input')) dx < 0 ? nextPage() : prevPage();
});

function vibe(ms) { if (prefs.vibe && navigator.vibrate) navigator.vibrate(ms); }

/** Azioni eseguite dal pannello stesso (come sul pannellino). */
function localAction(a) {
  if (a.startsWith('page:')) showPageId(a.slice(5));
  else if (a === 'page_next') nextPage();
  else if (a === 'page_prev') prevPage();
  else if (a === 'theme_next') {
    const ids = Object.keys(S.themes);
    const curId = prefs.theme || (S.cfg && S.cfg.theme);
    prefs.theme = ids[(ids.indexOf(curId) + 1) % ids.length];
    savePrefs(); applyTheme(); fillThemeSelect();
    toast(T('Tema ', 'Theme ') + S.themes[prefs.theme].name);
  } else if (a === 'settings') openDrawer();
  else if (a === 'saver') showSaver();
  else if (a.startsWith('brightness')) toast(T('Regola la luminosità dalle impostazioni del dispositivo', "Adjust the brightness from the device's settings"));
}

// ------------------------------------------------------------------ multimedia

function buildMedia(sec) {
  const v = {};
  const root = el('div', 'media');
  const now = el('div', 'card now');
  const top = el('div', 'top');
  v.cover = makeCover();
  const info = el('div', 'info');
  v.app = el('div', 'app');
  v.ttl = el('div', 'ttl');
  v.art = el('div', 'art');
  const prog = el('div', 'prog');
  v.pos = el('span');
  const bar = el('div', 'bar');
  v.bar = el('i');
  bar.appendChild(v.bar);
  v.dur = el('span');
  prog.append(v.pos, bar, v.dur);
  const ctrls = el('div', 'ctrls');
  const mk = (cls, icon, cmd) => {
    const b = el('button', 'cbtn ' + cls);
    b.innerHTML = icon;
    b.onclick = () => { vibe(12); send({ t: 'cmd', cmd }); };
    return b;
  };
  v.play = mk('big', ICONS.play, 'media.playpause');
  ctrls.append(mk('', ICONS.prev, 'media.prev'), v.play, mk('', ICONS.next, 'media.next'));
  info.append(v.app, v.ttl, v.art, prog);
  top.append(v.cover, info);
  now.append(top, ctrls);

  const vol = el('div', 'card vol');
  v.mute = el('button', 'tog');
  v.mute.onclick = () => send({ t: 'cmd', cmd: 'volume.mute' });
  v.range = el('input');
  v.range.type = 'range';
  v.range.min = 0; v.range.max = 100;
  let last = 0;
  v.range.addEventListener('input', () => {
    S.dragVol = Date.now();
    v.val.textContent = v.range.value + '%';
    v.range.style.setProperty('--p', v.range.value + '%');
    if (Date.now() - last > 120) { last = Date.now(); send({ t: 'cmd', cmd: 'volume.set', v: +v.range.value }); }
  });
  v.range.addEventListener('change', () => { S.dragVol = Date.now(); send({ t: 'cmd', cmd: 'volume.set', v: +v.range.value }); });
  v.val = el('span', 'val');
  v.mic = el('button', 'tog');
  v.mic.onclick = () => send({ t: 'cmd', cmd: 'mic.mute' });
  vol.append(v.mute, v.range, v.val, v.mic);
  root.append(now, vol);
  sec.appendChild(root);
  (S.views.media = S.views.media || []).push(v);
}

const fmtTime = (s) => {
  s = Math.max(0, Math.floor(s || 0));
  const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), x = String(s % 60).padStart(2, '0');
  return h ? `${h}:${String(m).padStart(2, '0')}:${x}` : `${m}:${x}`;
};

function mediaPos() {
  const m = S.media;
  if (!m) return 0;
  let p = m.pos || 0;
  if (m.playing) p += (Date.now() - S.mediaT0) / 1000;
  return m.dur ? Math.min(p, m.dur) : p;
}

const NOTE = svg('<path d="M9 18V5l11-2v13"/><circle cx="6" cy="18" r="3"/><circle cx="17" cy="16" r="3"/>');

function makeCover() {
  const c = el('div', 'cover');
  c.innerHTML = NOTE;
  return c;
}

/** Copertina del brano (dal PC), o la nota se non c'e'. */
function setCover(c) {
  const m = S.media;
  const id = m && m.art ? m.art : '';
  if (c._id === id) return;
  c._id = id;
  if (id) {
    c.style.backgroundImage = `url("/art?k=${encodeURIComponent(key)}&v=${id}")`;
    c.innerHTML = '';
  } else {
    c.style.backgroundImage = '';
    c.innerHTML = NOTE;
  }
}

/** Riquadro compatto del brano in riproduzione (pagine dei lettori). */
function buildStrip() {
  const v = {};
  const st = el('div', 'card strip');
  v.cover = makeCover();
  const si = el('div', 'si');
  v.ttl = el('div', 'st');
  v.sub = el('div', 'ss');
  const prog = el('div', 'prog');
  v.pos = el('span');
  const bar = el('div', 'bar');
  v.bar = el('i');
  bar.appendChild(v.bar);
  v.dur = el('span');
  prog.append(v.pos, bar, v.dur);
  si.append(v.ttl, v.sub, prog);
  st.append(v.cover, si);
  (S.views.strip = S.views.strip || []).push(v);
  return st;
}

function updateMedia() {
  for (const v of S.views.strip || []) {
    const m = S.media;
    setCover(v.cover);
    v.ttl.textContent = m ? m.title || m.app : T('Nessuna riproduzione', 'Nothing playing');
    v.sub.textContent = m ? [m.artist, m.album].filter(Boolean).join(' · ') : '';
    updateMediaPos(v);
  }
  for (const v of S.views.media || []) {
    const m = S.media;
    v.app.textContent = m ? m.app || T('In riproduzione', 'Now playing') : T('Nessuna riproduzione', 'Nothing playing');
    v.ttl.textContent = m ? m.title || '' : '';
    v.art.textContent = m ? [m.artist, m.album].filter(Boolean).join(' · ') : '';
    v.play.innerHTML = m && m.playing ? ICONS.pause : ICONS.play;
    setCover(v.cover);
    updateMediaPos(v);
    const vol = S.volume;
    if (Date.now() - S.dragVol > 1500) {
      v.range.value = vol.v;
      v.range.style.setProperty('--p', vol.v + '%');
      v.val.textContent = vol.v + '%';
    }
    v.mute.innerHTML = vol.mute ? ICONS.mute : ICONS.vol;
    v.mute.classList.toggle('on', !!vol.mute);
    v.mic.innerHTML = vol.mic_mute ? ICONS.micOff : ICONS.mic;
    v.mic.classList.toggle('on', !!vol.mic_mute);
  }
}

function updateMediaPos(v) {
  const m = S.media, p = mediaPos();
  v.pos.textContent = m && m.dur ? fmtTime(p) : '';
  v.dur.textContent = m && m.dur ? fmtTime(m.dur) : '';
  v.bar.style.width = m && m.dur ? (100 * p) / m.dur + '%' : '0';
}

// ------------------------------------------------------------------ stato del PC

const RINGS = [['cpu', 'CPU'], ['ram', 'RAM'], ['gpu', 'GPU'], ['disk', () => T('Disco', 'Disk')]];

function buildStats(sec) {
  const v = { rings: {} };
  const root = el('div', 'stats');
  const rings = el('div', 'rings');
  for (const [k, name] of RINGS) {
    const c = el('div', 'card ring');
    const g = el('div', 'g');
    const b = el('b', null, '--');
    g.appendChild(b);
    c.append(g, el('span', null, typeof name === 'function' ? name() : name));
    rings.appendChild(c);
    v.rings[k] = { g, b };
  }
  const lower = el('div', 'lower');
  const chart = el('div', 'card chart');
  const lg = el('div', 'legend');
  lg.innerHTML = '<span><i style="background:var(--primary)"></i>CPU</span><span><i style="background:var(--accent)"></i>RAM</span>';
  v.svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  v.svg.setAttribute('viewBox', '0 0 90 40');
  v.svg.setAttribute('preserveAspectRatio', 'none');
  v.svg.innerHTML = '<polyline class="cpu" style="stroke:var(--primary)" vector-effect="non-scaling-stroke"/>' +
    '<polyline class="ram" style="stroke:var(--accent)" vector-effect="non-scaling-stroke"/>';
  chart.append(lg, v.svg);
  const info = el('div', 'card info');
  v.host = el('div', 'host', 'PC');
  v.net = el('div');
  v.ram = el('div');
  v.up = el('div');
  info.append(v.host, v.net, v.ram, v.up);
  lower.append(chart, info);
  root.append(rings, lower);
  sec.appendChild(root);
  sec.classList.add('scroll');
  (S.views.stats = S.views.stats || []).push(v);
}

const fmtRate = (b) => (b >= 1e6 ? (b / 1e6).toFixed(1) + ' MB/s' : b >= 1e3 ? Math.round(b / 1e3) + ' KB/s' : Math.round(b) + ' B/s');

function fmtUptime(s) {
  const d = Math.floor(s / 86400), h = Math.floor((s % 86400) / 3600), m = Math.floor((s % 3600) / 60);
  return d ? `${d} ${T('g', 'd')} ${h} h` : h ? `${h} h ${m} min` : `${m} min`;
}

function updateStats() {
  const s = S.stats;
  for (const v of S.views.stats || []) {
    for (const [k] of RINGS) {
      const val = s ? s[k] : -1, r = v.rings[k];
      const ok = typeof val === 'number' && val >= 0;
      r.b.textContent = ok ? val + '%' : '--';
      r.g.style.setProperty('--v', ok ? val : 0);
      r.g.style.setProperty('--c', !ok ? 'var(--surface2)' : val > 90 ? 'var(--err)' : val > 75 ? 'var(--warn)' : 'var(--primary)');
    }
    for (const k of ['cpu', 'ram']) {
      const h = S.hist[k], off = 90 - h.length;
      v.svg.querySelector('.' + k).setAttribute('points', h.map((y, i) => `${off + i},${40 - (y * 38) / 100 - 1}`).join(' '));
    }
    if (!s) continue;
    v.host.textContent = s.host || 'PC';
    v.net.textContent = `↑ ${fmtRate(s.up)}   ↓ ${fmtRate(s.down)}`;
    v.ram.textContent = `RAM ${(s.ram_used / 1024).toFixed(1)} / ${(s.ram_total / 1024).toFixed(1)} GB`;
    v.up.textContent = T('Acceso da ', 'Up for ') + fmtUptime(s.uptime || 0);
  }
}

// ------------------------------------------------------------------ notifiche

function buildNotifs(sec) {
  const v = {};
  const root = el('div', 'notifs');
  const head = el('div', 'nhead');
  v.count = el('span');
  const clr = el('button');
  clr.innerHTML = ICONS.trash + ' ' + T('Cancella tutte', 'Clear all');
  clr.onclick = () => { S.notifs = []; updateNotifs(); send({ t: 'notify_dismiss' }); };
  head.append(v.count, clr);
  v.list = el('div', 'notifs');
  root.append(head, v.list);
  sec.appendChild(root);
  sec.classList.add('scroll');
  (S.views.notifs = S.views.notifs || []).push(v);
}

function ago(ts) {
  const s = Math.max(0, (Date.now() + S.offset) / 1000 - ts);
  if (s < 60) return T('ora', 'now');
  if (s < 3600) return Math.floor(s / 60) + T(' min fa', ' min ago');
  if (s < 86400) return Math.floor(s / 3600) + T(' h fa', ' h ago');
  return Math.floor(s / 86400) + T(' g fa', ' d ago');
}

function updateNotifs() {
  for (const v of S.views.notifs || []) {
    const n = S.notifs.length;
    v.count.textContent = n ? `${n} ${n === 1 ? T('notifica', 'notification') : T('notifiche', 'notifications')}` : '';
    v.list.textContent = '';
    if (!n) {
      const e = el('div', 'empty');
      e.innerHTML = ICONS.bell + T('Nessuna notifica', 'No notifications');
      v.list.appendChild(e);
      continue;
    }
    for (const it of S.notifs) {
      const c = el('button', 'card notif');
      c.style.textAlign = 'left';
      const h = el('div', 'h');
      h.append(el('span', null, it.app || T('Notifica', 'Notification')), el('span', null, ago(it.ts)));
      c.appendChild(h);
      if (it.title) c.appendChild(el('div', 't', it.title));
      if (it.body) c.appendChild(el('div', 'b', it.body));
      c.onclick = () => {
        S.notifs = S.notifs.filter((x) => x.id !== it.id);
        updateNotifs();
        send({ t: 'notify_dismiss', id: it.id });
      };
      v.list.appendChild(c);
    }
  }
}

// ------------------------------------------------------------------ orologio

const DAYS = ['Domenica', 'Lunedì', 'Martedì', 'Mercoledì', 'Giovedì', 'Venerdì', 'Sabato'];
const MONTHS = ['gennaio', 'febbraio', 'marzo', 'aprile', 'maggio', 'giugno', 'luglio', 'agosto', 'settembre', 'ottobre', 'novembre', 'dicembre'];
const DAYS_EN = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const MONTHS_EN = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

/** Ora del PC (con il suo fuso, se noto). */
function pcNow() {
  const t = Date.now() + S.offset;
  if (S.tz == null) return { d: new Date(t), utc: false };
  return { d: new Date(t + S.tz * 1000), utc: true };
}

function timeParts() {
  const { d, utc } = pcNow();
  const g = (f) => d[(utc ? 'getUTC' : 'get') + f]();
  return { h: g('Hours'), m: g('Minutes'), s: g('Seconds'), wd: g('Day'), day: g('Date'), mon: g('Month'), y: g('FullYear') };
}

function buildClock(sec) {
  const v = {};
  const root = el('div', 'clock');
  v.time = el('div', 'time', '--:--');
  const s = el('div', 'sec');
  v.sec = el('i');
  s.appendChild(v.sec);
  v.date = el('div', 'date');
  v.extra = el('div', 'extra');
  root.append(v.time, s, v.date, v.extra);
  sec.appendChild(root);
  (S.views.clock = S.views.clock || []).push(v);
}

function updateClock() {
  const t = timeParts();
  const hm = `${String(t.h).padStart(2, '0')}:${String(t.m).padStart(2, '0')}`;
  $('#topClock').textContent = hm;
  $('#saverTime').textContent = hm;
  const date = T(`${DAYS[t.wd]} ${t.day} ${MONTHS[t.mon]} ${t.y}`, `${DAYS_EN[t.wd]}, ${MONTHS_EN[t.mon]} ${t.day}, ${t.y}`);
  $('#saverDate').textContent = date;
  for (const v of S.views.clock || []) {
    v.time.textContent = hm;
    v.sec.style.width = (t.s * 100) / 59 + '%';
    v.date.textContent = date;
    const m = S.media;
    v.extra.textContent = m && m.playing ? `♪  ${m.title}${m.artist ? ' - ' + m.artist : ''}`
      : S.stats ? `CPU ${S.stats.cpu}%   RAM ${S.stats.ram}%` : '';
  }
}

// ------------------------------------------------------------------ Claude

function buildClaude(sec, p) {
  const v = {};
  const root = el('div', 'claude');
  const st = el('div', 'card cst');
  v.dot = el('div', 'd');
  const col = el('div');
  col.style.minWidth = '0';
  v.state = el('div', 's');
  v.project = el('div', 'p');
  v.detail = el('div', 'dt');
  v.more = el('div', 'more');
  col.append(v.state, v.project, v.detail, v.more);
  st.append(v.dot, col);
  const act = el('div', 'card cact');
  v.actIcon = el('i');
  v.act = el('span');
  act.append(v.actIcon, v.act);
  v.info = el('div', 'cinfo');
  root.append(st, act, v.info, makeGrid(p, 1));
  sec.appendChild(root);
  (S.views.claude = S.views.claude || []).push(v);
}

const fmtTok = (t) => (t >= 1e6 ? (t / 1e6).toFixed(1) + 'M' : t >= 1e3 ? Math.floor(t / 1e3) + 'k' : String(t || 0));

function updateClaude() {
  const c = S.claude, valid = !!c;
  const st = valid ? c.state : 'idle';
  const map = {
    working: ['var(--primary)', T('Al lavoro', 'Working'), ICONS.play],
    waiting: ['var(--warn)', T('Aspetta te', 'Waiting for you'), ICONS.bell],
    done: ['var(--ok)', T('Ha finito', 'Done'), ICONS.ok],
  };
  const [color, txt, icon] = map[st] || ['var(--muted)', T('Inattivo', 'Idle'), ICONS.pause];
  for (const v of S.views.claude || []) {
    v.dot.style.background = color;
    v.dot.style.color = color;   // alone dello stesso colore (currentColor)
    v.dot.classList.toggle('pulse', st === 'working' || st === 'waiting');
    v.state.textContent = txt;
    v.state.style.color = color;
    v.project.textContent = valid && c.project ? c.project : T('Nessuna sessione', 'No session');
    v.detail.textContent = valid ? c.detail || '' : T("Installa l'integrazione dall'app WinPanel", 'Install the integration from the WinPanel app');
    v.more.textContent = valid && c.sessions > 1 ? `${c.sessions} ${T('sessioni aperte', 'open sessions')}` : '';
    v.actIcon.innerHTML = icon;
    v.actIcon.style.color = color;
    v.act.textContent = valid && c.activity ? c.activity : T('Nessuna attività', 'No activity');
    v.info.textContent = valid
      ? [`${T('Token oggi', 'Tokens today')} ${fmtTok(c.tokens_today)}`, `${T('ultime 5 ore', 'last 5 hours')} ${fmtTok(c.tokens_5h)}`,
        c.ctx >= 0 ? `${T('contesto', 'context')} ${c.ctx}%` : '', c.model || ''].filter(Boolean).join('  ·  ')
      : '';
  }
}

// ------------------------------------------------------------------ menu, salvaschermo, toast

function openDrawer() { closePicker(); fillThemeSelect(); updateInfo(); $('#drawer').classList.remove('hidden'); }
function closeDrawer() { $('#drawer').classList.add('hidden'); }
$('#menuBtn').onclick = openDrawer;

// tendina delle pagine sotto il titolo
function openPicker() { fillPageList(); $('#picker').classList.remove('hidden'); const c = $('#pickerList .cur'); if (c) c.scrollIntoView({ block: 'center' }); }
function closePicker() { $('#picker').classList.add('hidden'); }
$('#title').onclick = () => ($('#picker').classList.contains('hidden') ? openPicker() : closePicker());
$('#picker').addEventListener('click', (e) => { if (e.target.id === 'picker') closePicker(); });
$('#drawer').addEventListener('click', (e) => { if (e.target.id === 'drawer' || e.target.closest('[data-close]')) closeDrawer(); });

function fillPageList() {
  const l = $('#pickerList');
  l.textContent = '';
  S.pages.forEach((p, i) => {
    const b = el('button', i === S.cur ? 'cur' : '');
    b.append(el('i'), document.createTextNode(p.name));
    b.onclick = () => { closePicker(); showIndex(i, i > S.cur ? 1 : -1); };
    l.appendChild(b);
  });
}

function updateInfo() {
  const host = S.cfg ? S.cfg.host : '';
  $('#info').textContent = (S.connected ? `${T('Collegato a', 'Connected to')} ${host || 'PC'}` : T('Non collegato', 'Not connected')) +
    ` · ${location.host}. ` + (window.isSecureContext
      ? T("Per averla come app usa «Installa app» o «Aggiungi a schermata Home» dal menu del browser.",
        'To use it as an app, choose "Install app" or "Add to Home screen" from the browser menu.')
      : T("Il browser non la considera sicura (HTTP): per «Installa app» in Chrome abilita questo indirizzo in " +
        "chrome://flags › «Insecure origins treated as secure».",
        'The browser does not consider it secure (HTTP): to get "Install app" in Chrome, enable this address in ' +
        'chrome://flags › "Insecure origins treated as secure".'));
}

for (const [id, k] of [['optVibe', 'vibe'], ['optFull', 'autoFull']]) {
  const c = $('#' + id);
  c.checked = !!prefs[k];
  c.onchange = () => { prefs[k] = c.checked; savePrefs(); };
}
// icona nella barra in alto: entra/esce dallo schermo intero
const FULL_IN = '<svg viewBox="0 0 24 24"><path d="M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5"/></svg>';
const FULL_OUT = '<svg viewBox="0 0 24 24"><path d="M9 4v5H4M20 9h-5V4M15 20v-5h5M4 15h5v5"/></svg>';
function updateFullIcon() {
  const b = $('#fullTop');
  if (!document.documentElement.requestFullscreen) { b.classList.add('hidden'); return; }
  const on = !!document.fullscreenElement || launchedFull();
  b.innerHTML = on ? FULL_OUT : FULL_IN;
  b.classList.toggle('exit', on);
  b.title = on ? T('Esci dallo schermo intero', 'Exit full screen') : T('Schermo intero', 'Full screen');
  b.setAttribute('aria-label', b.title);
}
$('#fullTop').onclick = () => {
  if (document.fullscreenElement) goFull(true);
  else if (launchedFull()) toast(T("Aperta a tutto schermo dal sistema: chiudila o reinstallala per la modalità con l'icona",
    'Opened full screen by the system: close or reinstall it to use the icon mode'));
  else { autoFullOff = false; goFull(false); }
};
document.addEventListener('fullscreenchange', updateFullIcon);

// cambio pagina automatico (segue il programma in primo piano sul PC), per questo dispositivo
function updateFollowIcon() {
  const b = $('#followTop');
  b.classList.toggle('on', !!prefs.follow);
  b.title = prefs.follow ? T('Cambio pagina automatico: attivo', 'Automatic page switching: on') : T('Cambio pagina automatico: spento', 'Automatic page switching: off');
  b.setAttribute('aria-pressed', prefs.follow ? 'true' : 'false');
}
$('#followTop').onclick = () => {
  prefs.follow = !prefs.follow;
  savePrefs();
  updateFollowIcon();
  toast(prefs.follow ? T('Cambio pagina automatico attivo', 'Automatic page switching on') : T('Cambio pagina automatico spento', 'Automatic page switching off'));
};
$('#saverBtn').onclick = () => { closeDrawer(); showSaver(); };
$('#forgetBtn').onclick = () => {
  localStorage.removeItem('wp.key');
  key = '';
  if (S.ws) { const w = S.ws; S.ws = null; w.close(); }
  closeDrawer();
  showLogin();
};

let autoFullOff = false;
function goFull(force) {
  const d = document.documentElement;
  if (document.fullscreenElement || !d.requestFullscreen) {
    // uscita voluta dal pulsante: niente tutto schermo automatico fino alla prossima apertura
    if (force && document.fullscreenElement) { autoFullOff = true; document.exitFullscreen(); }
    return;
  }
  d.requestFullscreen({ navigationUI: 'hide' }).catch(() => {});
}
// tutto schermo al primo tocco (e di nuovo dopo esserne usciti), se il browser non l'ha gia' aperta cosi'
const launchedFull = () => matchMedia('(display-mode: fullscreen)').matches;
addEventListener('pointerdown', (e) => {
  if (e.target.closest && e.target.closest('#fullTop')) return;   // l'icona lo gestisce da se'
  if (prefs.autoFull && !autoFullOff && !document.fullscreenElement && !launchedFull()) goFull(false);
}, { capture: true });

// niente richiesta automatica di installazione di Chrome (ricompare a ogni apertura se l'app non e' una WebAPK):
// la si offre dal menu
let installEvt = null;
addEventListener('beforeinstallprompt', (e) => {
  e.preventDefault();
  installEvt = e;
  $('#installBtn').classList.remove('hidden');
});
addEventListener('appinstalled', () => { installEvt = null; $('#installBtn').classList.add('hidden'); });
$('#installBtn').onclick = async () => {
  if (!installEvt) return;
  closeDrawer();
  installEvt.prompt();
  try { await installEvt.userChoice; } catch (e) {}
  installEvt = null;
  $('#installBtn').classList.add('hidden');
};

function showSaver() { $('#saver').classList.remove('hidden'); updateClock(); }
$('#saver').addEventListener('pointerdown', (e) => { e.stopPropagation(); setTimeout(() => $('#saver').classList.add('hidden'), 50); });

let toastTimer = 0;
function toast(text, title) {
  const t = $('#toast');
  t.innerHTML = '';
  if (title) t.appendChild(el('b', null, title));
  t.appendChild(document.createTextNode(text || ''));
  t.classList.add('show');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => t.classList.remove('show'), title ? 4500 : 2200);
}

// schermo sempre acceso (solo dove il browser lo permette)
let wakeLock = null;
async function keepAwake() {
  try { if ('wakeLock' in navigator && document.visibilityState === 'visible') wakeLock = await navigator.wakeLock.request('screen'); } catch (e) {}
}
document.addEventListener('visibilitychange', () => {
  keepAwake();
  if (document.visibilityState === 'visible' && (!S.ws || S.ws.readyState > 1)) { S.retry = 0; connect(); }
});

// ------------------------------------------------------------------ cicli

function tick() {
  updateClock();
  for (const v of S.views.media || []) updateMediaPos(v);
  for (const v of S.views.strip || []) updateMediaPos(v);
}
setInterval(tick, 1000);
setInterval(() => { if (S.notifs.length) updateNotifs(); }, 60000);

let resizeTimer = 0;
let lastPortrait = innerHeight > innerWidth, lastNarrow = innerWidth < 900;
addEventListener('resize', () => {
  clearTimeout(resizeTimer);
  resizeTimer = setTimeout(() => {
    const p = innerHeight > innerWidth, n = innerWidth < 900;
    if (S.cfg && (p !== lastPortrait || n !== lastNarrow)) buildPages(S.pages[S.cur] && S.pages[S.cur].id);
    lastPortrait = p; lastNarrow = n;
  }, 200);
});
addEventListener('keydown', (e) => {
  if (e.target.tagName === 'INPUT') return;
  if (e.key === 'ArrowRight') nextPage();
  else if (e.key === 'ArrowLeft') prevPage();
});

// service worker: rende la webapp installabile (solo in un contesto sicuro: HTTPS, localhost o indirizzo
// abilitato in chrome://flags)
if ('serviceWorker' in navigator && window.isSecureContext) navigator.serviceWorker.register('/sw.js').catch(() => {});

applyLang();
keepAwake();
updateFullIcon();
updateFollowIcon();
updateClock();
connect();
