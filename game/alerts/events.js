'use strict';
// Shows what Ostrich Farm sends. Every text is set as plain text, never as HTML.
const inObs = 'obsstudio' in window || new URLSearchParams(location.search).has('obs');
const stage = document.getElementById('stage');
let socket, settings = { width: 1920, height: 1080, background: '', volume: 1 }, current = null, soundOn = false, headContext = null;
const faces = new Map();

function fit() {
  const { width: w, height: h } = settings, k = Math.min(innerWidth / w, innerHeight / h);
  stage.style.width = w + 'px'; stage.style.height = h + 'px'; stage.style.transform = `scale(${k}) translate(-50%, -50%)`;
  document.body.style.background = inObs ? 'transparent' : settings.background || 'transparent';
}
addEventListener('resize', fit);
const tell = m => { if (socket && socket.readyState === 1) socket.send(JSON.stringify(m)); };
const problem = (a, text) => tell({ type: 'problem', id: a.id, text });

function connect() {
  socket = new WebSocket(`ws://${location.host}/live?obs=${inObs ? 1 : 0}`); socket.binaryType = 'blob';
  socket.onmessage = async e => {
    if (typeof e.data !== 'string') { drawHead(e.data); return; }
    const m = JSON.parse(e.data);
    if (m.type === 'settings') { settings = m; fit(); if (current) volumes(); }
    else if (m.type === 'sound') { soundOn = m.on; if (current) volumes(); }
    else if (m.type === 'play') play(m);
    else if (m.type === 'stop') stop(m.now);
    else if (m.type === 'entry') entry(m);
    else if (m.type === 'close' && !inObs) window.close();
  };
  // Ostrich Farm may be closed and started again while OBS keeps running.
  socket.onclose = () => { stop(true); setTimeout(connect, 1500); };
}

async function drawHead(blob) {
  if (!headContext) return; const c = headContext, picture = await createImageBitmap(blob);
  if (c.canvas.width !== picture.width) { c.canvas.width = picture.width; c.canvas.height = picture.height; }
  c.clearRect(0, 0, c.canvas.width, c.canvas.height); c.drawImage(picture, 0, 0); picture.close();
}

// Fonts that come with one weight only are made bold by the browser. The standard font has all weights.
async function face(name) {
  name = name || 'standard'; if (!faces.has(name)) faces.set(name, (async () => {
    try { const f = new FontFace('farm-' + name, `url("/font/${encodeURIComponent(name)}")`, { weight: name === 'standard' ? '200 800' : '400' }); await f.load(); document.fonts.add(f); return `"farm-${name.replace(/["\\]/g, '')}", `; } catch { return `"${name.replace(/["\\]/g, '')}", `; }
  })()); return faces.get(name);
}

const rgba = (hex, a) => `rgba(${parseInt(hex.slice(1, 3), 16)}, ${parseInt(hex.slice(3, 5), 16)}, ${parseInt(hex.slice(5, 7), 16)}, ${a})`;
const moves = {
  none: [], fade: [{ opacity: 0 }, { opacity: 1 }], slide: [{ opacity: 0, translate: '-60px 0' }, { opacity: 1, translate: '0 0' }],
  pop: [{ opacity: 0, scale: 0.6 }, { opacity: 1, scale: 1.06, offset: 0.65 }, { opacity: 1, scale: 1 }],
  bounce: [{ opacity: 0, translate: '0 -90px' }, { opacity: 1, translate: '0 0', offset: 0.45 }, { translate: '0 -26px', offset: 0.65 }, { translate: '0 0', offset: 0.82 }, { translate: '0 -8px', offset: 0.91 }, { translate: '0 0' }],
};

// The streamer's formatting arrives as runs. What a viewer wrote is only ever text inside one of them.
async function write(t, p) {
  const heavy = f => !f || f === 'standard' || f.startsWith('system:');
  for (const r of p.runs) {
    const s = document.createElement('span'), font = r.font || p.font, k = r.script === 'normal' ? 1 : 0.62, bold = r.bold ?? p.bold ?? heavy(font); s.textContent = r.text;
    const st = s.style; if (r.font) st.fontFamily = await face(r.font === 'standard' ? '' : r.font.replace(/^system:/, '')) + 'sans-serif'; st.fontWeight = bold ? 700 : 400; if (r.italic || p.italic) st.fontStyle = 'italic'; if (r.underline || p.underline) st.textDecoration = 'underline';
    const size = (r.size ? r.size / p.size : 1) * k; if (size !== 1) st.fontSize = size + 'em'; if (r.script !== 'normal') { st.verticalAlign = r.script === 'super' ? '0.55em' : '-0.25em'; st.lineHeight = 0; } if (r.color) st.color = r.color; t.append(s);
  }
}

async function play(m) {
  const same = current && current.held && m.held && current.key === m.key; // only the arrangement changed: leave a running video alone
  const old = current; if (!same) stop(true);
  const a = current = Object.assign(m, { players: same ? old.players : [], waiting: same ? old.waiting : new Set() }), keep = same ? old.video : null;
  const boxes = []; headContext = null;
  for (const p of m.parts) {
    const reuse = p.part === 'video' && keep, box = reuse || document.createElement('div'); box.className = 'part ' + p.part; Object.assign(box.style, { left: p.x * 100 + '%', top: p.y * 100 + '%', width: p.w * 100 + '%', height: p.h * 100 + '%', zIndex: p.order, background: p.back && !p.capsule ? rgba(p.back, p.backOpacity) : '', borderRadius: p.back && !p.capsule ? '14px' : '' });
    if (p.part === 'frame') { box.info = p; }
    else if (p.part === 'video') { a.video = box; box.classList.toggle('unseen', !p.shown); }
    else if (p.part === 'image') { const i = new Image(); i.alt = ''; i.onerror = () => { if (a === current) problem(a, 'The picture could not be loaded.'); }; i.src = p.source; box.append(i); }
    else if (p.part === 'head') { const c = document.createElement('canvas'); box.append(c); headContext = c.getContext('2d'); }
    else {
      const t = document.createElement('div'); t.className = 'words'; box.append(t); box.info = p; if (p.back && !p.capsule) box.classList.add('plate'); if (p.part === 'message') a.message = t;
      Object.assign(t.style, { color: p.color, textAlign: p.align, fontSize: p.size + 'px', webkitTextStroke: p.outline ? `${p.outline * 2}px ${p.outlineColor}` : '' });
      box.dataset.font = p.font; box.dataset.size = p.size;
    }
    boxes.push(box);
  }
  for (const b of boxes) if (b.dataset.font !== undefined) { b.firstChild.style.fontFamily = await face(b.dataset.font) + 'sans-serif'; await write(b.firstChild, b.info); }
  if (current !== a) return;
  if (same) for (const c of [...stage.children]) if (c !== keep) c.remove();
  for (const b of boxes) if (b !== keep) stage.append(b);
  // Long names get smaller letters instead of being cut off.
  for (const b of boxes) { const t = b.querySelector('.words'); if (!t) continue; let size = +b.dataset.size; const c = b.info.capsule, room = (whole, pad) => Math.min(whole - 2 * pad, whole / (1 + 2 * c.grow)), high = c ? room(b.clientHeight, c.padY) : b.clientHeight - parseFloat(getComputedStyle(b).paddingTop) * 2;
    if (c) { t.style.maxWidth = Math.max(20, room(b.clientWidth, c.padX)) + 'px'; t.style.width = c.hug ? 'fit-content' : '100%'; }
    while (size > 9 && (t.offsetHeight > high + 1 || t.scrollWidth > t.clientWidth + 1)) t.style.fontSize = (size *= 0.94) + 'px'; }
  for (const b of boxes) if (b.info && b.info.capsule) wrap(b);
  if (!same) {
    boxes.forEach((b, i) => { if (!b.classList.contains('unseen') && moves[m.entrance].length && !m.elapsed) b.animate(moves[m.entrance], { duration: 620, delay: i * 90, easing: m.entrance === 'fade' ? 'ease-out' : 'cubic-bezier(.2,.8,.3,1)', fill: 'backwards' }); });
    if (m.sound && !m.held && !m.elapsed) sound(a); if (m.media) media(a); over(a, null);
  }
}

/** Puts the capsule behind the words, or fills the box with it. */
function wrap(b) {
  const p = b.info, c = p.capsule, t = b.querySelector('.words'); let x = 0, y = 0, w = b.clientWidth, h = b.clientHeight;
  if (t && c.hug) { const around = (n, pad) => n + 2 * Math.max(pad, c.grow * n); w = Math.min(w, around(t.offsetWidth, c.padX)); h = Math.min(h, around(t.offsetHeight, c.padY)); x = p.align === 'left' ? 0 : p.align === 'right' ? b.clientWidth - w : (b.clientWidth - w) / 2; y = (b.clientHeight - h) / 2; }
  // The words stand in the middle of their shape, whichever side the shape is on.
  if (t) { t.style.position = 'absolute'; t.style.left = x + (w - t.offsetWidth) / 2 + 'px'; t.style.top = y + (h - t.offsetHeight) / 2 + 'px'; }
  let e; if (c.kind === 'own') { e = new Image(); e.alt = ''; e.src = c.source; e.style.width = w + 'px'; e.style.height = h + 'px'; e.style.opacity = c.opacity; e.onerror = () => { if (current) problem(current, 'The picture of the capsule could not be loaded.'); }; }
  else e = capsules.draw(c, w, h, c.aim ? [c.aim[0] - b.offsetLeft - x, c.aim[1] - b.offsetTop - y] : null);
  e.classList.add('capsule'); e.style.left = x + 'px'; e.style.top = y + 'px'; b.prepend(e);
}

// ---- Sound and video -------------------------------------------------------------------------------

function volumes() { for (const p of current.players) p.level(); }
const level = v => soundOn && !current.held ? Math.min(1, v * settings.volume) : 0;
function over(a, what) { a.waiting.delete(what); if (a === current && a.waiting.size === 0) tell({ type: 'ended', id: a.id }); }

function start(a, e, volume, what) {
  const set = () => { e.volume = level(volume); e.muted = e.volume === 0; }; set(); a.waiting.add(what);
  e.onended = () => over(a, what); e.onerror = () => { if (a !== current) return; problem(a, `The ${what} could not be played.`); over(a, what); };
  a.players.push({ level: set, stop: () => { e.onerror = e.onended = null; e.pause(); e.removeAttribute('src'); e.load(); } });
  e.play().catch(x => { if (a !== current || x.name === 'AbortError') return; if (x.name === 'NotAllowedError') { problem(a, 'The browser holds back sound until you click once in the overlay window.'); addEventListener('pointerdown', () => { if (a === current) e.play(); }, { once: true }); } });
}
function sound(a) { const e = new Audio(a.sound); start(a, e, a.soundVolume, 'sound'); }

/** Somebody walks in. Plays beside whatever else is going on. */
function entry(m) {
  if (!soundOn) return; const e = new Audio(m.source); e.volume = Math.min(1, m.volume * settings.volume);
  const failed = text => tell({ type: 'problem', id: -1, text }); e.onerror = () => failed('The file or link does not work.');
  e.play().catch(x => { if (x.name === 'NotAllowedError') failed('The browser holds back sound until you click once in the overlay window.'); });
}

function media(a) {
  const m = a.media, from = m.start + (a.elapsed || 0);
  if (m.kind === 'image') { const i = new Image(); i.onerror = () => problem(a, 'The picture could not be loaded.'); i.src = m.source; a.video.append(i); return; }
  if (m.kind === 'youTube') { youTube(a, m, from); return; }
  const e = document.createElement(m.kind === 'video' ? 'video' : 'audio'); e.src = m.source; e.playsInline = true; e.loop = !!a.held; if (from) e.addEventListener('loadedmetadata', () => { if (from < e.duration) e.currentTime = from; }, { once: true });
  a.video.append(e); start(a, e, a.mediaVolume, 'video');
}

let youTubeReady = null;
function loadYouTube() {
  return youTubeReady ??= new Promise((done, fail) => { window.onYouTubeIframeAPIReady = done; const s = document.createElement('script'); s.src = 'https://www.youtube.com/iframe_api'; s.onerror = () => { youTubeReady = null; s.remove(); fail(); }; document.head.append(s); });
}
async function youTube(a, m, from) {
  a.waiting.add('video'); const failed = text => { if (a !== current) return; problem(a, text); over(a, 'video'); };
  try { await loadYouTube(); } catch { failed('YouTube could not be reached.'); return; } if (a !== current) return;
  const spot = document.createElement('div'); a.video.append(spot); let running = false; const patience = setTimeout(() => { if (!running) failed('The YouTube video did not start.'); }, 12000);
  const why = { 2: 'This YouTube link is not valid.', 5: 'YouTube could not play this video.', 100: 'This YouTube video is private or was removed.', 101: 'The owner of this YouTube video does not allow it outside YouTube.', 150: 'The owner of this YouTube video does not allow it outside YouTube.', 153: 'YouTube refused the player (error 153).' };
  const set = () => { if (!p.setVolume) return; const v = level(a.mediaVolume); if (v > 0) { p.unMute(); p.setVolume(v * 100); } else p.mute(); };
  const p = new YT.Player(spot, { width: '100%', height: '100%', videoId: m.source, playerVars: { autoplay: 1, controls: 0, rel: 0, playsinline: 1, start: Math.floor(from), origin: location.origin }, events: {
    onReady: () => { if (a !== current) return; set(); p.playVideo(); },
    onStateChange: e => { if (e.data === 1) { running = true; clearTimeout(patience); set(); } if (e.data === 0) { if (a.held) { p.seekTo(m.start); p.playVideo(); } else over(a, 'video'); } },
    onError: e => { clearTimeout(patience); failed(why[e.data] || `YouTube reported error ${e.data}.`); }, onAutoplayBlocked: () => { if (a === current) problem(a, 'The browser holds back YouTube until you click once in the overlay window.'); } } });
  a.players.push({ level: set, stop: () => { clearTimeout(patience); try { p.destroy(); } catch { } } });
}

function stop(now) {
  const a = current; current = null; headContext = now ? null : headContext; if (!a) { if (now) stage.replaceChildren(); return; }
  const parts = [...stage.children];
  const end = () => { for (const p of a.players) p.stop(); for (const x of parts) x.remove(); }; if (now) { end(); return; }
  for (const x of parts) x.animate([{ opacity: x.classList.contains('unseen') ? 0 : 1 }, { opacity: 0 }], { duration: 380, fill: 'forwards' }); setTimeout(end, 380);
}
fit(); connect();
