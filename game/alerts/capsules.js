'use strict';
// Shapes that hold a text or a whole alert, worked out for every size. The same rules as core/Alerts/Capsule.cs.
const capsules = (() => {
  const TAU = Math.PI * 2, clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v)), hold = (v, lo, hi) => lo > hi ? (lo + hi) / 2 : clamp(v, lo, hi);
  const squircle = v => Math.sign(v) * Math.pow(Math.abs(v), 0.72), even = v => { const f = Math.floor(v), d = v - f; return d < 0.5 ? f : d > 0.5 ? f + 1 : f % 2 ? f + 1 : f; };
  const circle = (x, y, r) => Array.from({ length: 20 }, (_, i) => [x + Math.cos(i / 20 * TAU) * r, y + Math.sin(i / 20 * TAU) * r]);
  function round(w, h, r) {
    r = Math.min(r, Math.min(w, h) / 2); const p = [];
    for (const [x, y, a] of [[w - r, r, -Math.PI / 2], [w - r, h - r, 0], [r, h - r, Math.PI / 2], [r, r, Math.PI]]) for (let i = 0; i <= 8; i++) { const u = a + i / 8 * Math.PI / 2; p.push([x + Math.cos(u) * r, y + Math.sin(u) * r]); }
    return p;
  }
  function tail(p, w, h, [ax, ay]) {
    const cx = w / 2, cy = h / 2; if (ax > 0 && ax < w && ay > 0 && ay < h) return p; const dx = ax - cx, dy = ay - cy;
    const flat = Math.max(-ay, ay - h) >= Math.max(-ax, ax - w), k = flat ? h / 2 / Math.max(0.01, Math.abs(dy)) : w / 2 / Math.max(0.01, Math.abs(dx)); let gx = cx + dx * k, gy = cy + dy * k;
    let wide = clamp(Math.min(w, h) * 0.17, 9, 30); const r = Math.min(Math.min(h * 0.42, 42), Math.min(w, h) / 2);
    if (flat) gx = hold(gx, r + wide, w - r - wide); else { gy = hold(gy, r + wide * 0.5, h - r - wide * 0.5); wide = Math.min(wide, h * 0.24); }
    const ox = ax - gx, oy = ay - gy, far = Math.hypot(ox, oy), len = Math.min(far, clamp(h * 0.55, 26, 110)); if (len < 6) return p;
    const tip = [gx + ox / far * len, gy + oy / far * len]; let a = flat ? [gx - wide, gy] : [gx, gy - wide], b = flat ? [gx + wide, gy] : [gx, gy + wide]; if (flat ? gy > cy : gx < cx) [a, b] = [b, a];
    const at = flat ? gy > cy ? 18 : 0 : gx < cx ? 27 : 9; if (flat) return [...p.slice(0, at), a, tip, b, ...p.slice(at)];
    const left = gx < cx, rim = ([, y]) => { const over = clamp(r - Math.min(y, h - y), 0, r), x = r - Math.sqrt(r * r - over * over); return [left ? x : w - x, y]; }, out = ([x, y]) => Math.abs(y - gy) >= wide || (left ? x > r + 0.5 : x < w - r - 0.5); return [...p.slice(0, at).filter(out), rim(a), tip, rim(b), ...p.slice(at).filter(out)];
  }
  /** Pieces from back to front: { p: points, tone, line, edge, open }. */
  function shape(kind, w, h, aim, edge) {
    const l = [], add = (p, tone = 0, line = 0, isEdge = false, open = false) => l.push({ p, tone, line, edge: isEdge, open }), rim = p => { if (edge > 0) add(p, 0, edge, true); }; if (w < 4 || h < 4) return l;
    if (kind === 'bubble') { let p = round(w, h, Math.min(h * 0.42, 42)); if (aim) p = tail(p, w, h, aim); add(p); rim(p); }
    else if (kind === 'cloud') {
      const a = w / 2, b = h / 2, small = Math.min(w, h), bump = clamp(small * 0.42, 18, 64), inset = Math.min(bump * 0.36, small * 0.2), way = round(w - 2 * inset, h - 2 * inset, Math.min((small - 2 * inset) * 0.46, 70)), next = i => way[(i + 1) % way.length], long = i => Math.hypot(way[i][0] - next(i)[0], way[i][1] - next(i)[1]); let around = 0; way.forEach((_, i) => around += long(i));
      const n = Math.max(6, even(around / bump)), each = around / n, on = [], p = []; let gone = 0; for (let i = 0; i < way.length && on.length < n; i++) { const [x, y] = way[i], z = next(i), d = long(i); while (on.length < n && on.length * each <= gone + d) { const f = d < 1e-6 ? 0 : (on.length * each - gone) / d; on.push([inset + x + (z[0] - x) * f, inset + y + (z[1] - y) * f]); } gone += d; } while (on.length < n) on.push(on[0]);
      for (let i = 0; i < n; i++) { const q = on[i], z = on[(i + 1) % n], dx = z[0] - q[0], dy = z[1] - q[1], high = 0.40 + 0.10 * Math.sin(i * 2.1); for (let k = 0; k < 8; k++) { const u = k / 8 * Math.PI, f = 0.5 - 0.5 * Math.cos(u), g = Math.sin(u) * high; p.push([q[0] + dx * f + dy * g, q[1] + dy * f - dx * g]); } }
      if (aim) { let dx = aim[0] - a, dy = aim[1] - b; const far = Math.hypot(dx, dy); if (far > 1) { dx /= far; dy /= far; const out = Math.min(Math.abs(dx) < 1e-4 ? 1e9 : a / Math.abs(dx), Math.abs(dy) < 1e-4 ? 1e9 : b / Math.abs(dy)), left = Math.min(far - out, h * 0.75 + 20), r = clamp(h * 0.11, 7, 24); for (let i = 0; i < 2 && left > r; i++) { const s = out + left * (0.32 + 0.42 * i), q = circle(a + dx * s, b + dy * s, r * (1 - 0.38 * i)); add(q); if (edge > 0) add(q, 0, edge * 0.8, true); } } }
      add(p); rim(p);
    } else if (kind === 'sign') {
      const post = clamp(w * 0.05, 12, 34), down = h * 0.42, cut = clamp(h * 0.12, 6, 20), stick = [[w / 2 - post, h * 0.5], [w / 2 + post, h * 0.5], [w / 2 + post * 0.92, h + down], [w / 2 - post * 0.92, h + down]]; add(stick, -0.28); rim(stick);
      const n = clamp(even(h / 86), 1, 6), each = h / n;
      for (let i = 0; i < n; i++) {
        const y = i * each, s = (i % 2 === 0 ? 1 : -1) * cut * 0.35, q = [[cut * 0.5 + s, y], [w - cut * 0.6 + s, y + 1], [w + s, y + each * 0.32], [w - cut * 0.7 + s, y + each * 0.58], [w - cut * 0.2 + s, y + each - 1], [cut * 0.2 + s, y + each], [cut * 0.9 + s, y + each * 0.6], [s, y + each * 0.3]];
        add(q, i % 2 === 0 ? 0 : -0.07); for (const f of [0.28, 0.72]) add([[w * (0.08 + 0.05 * f) + s, y + each * f], [w * 0.4, y + each * (f + 0.03)], [w * (0.93 - 0.1 * f) + s, y + each * (f - 0.02)]], -0.14, Math.max(1.5, edge * 0.45), false, true);
        rim(q); for (const x of [cut * 1.7, w - cut * 1.9]) add(circle(x + s, y + each / 2, clamp(cut * 0.3, 2.5, 6)), -0.5);
      }
    } else if (kind === 'ribbon') {
      const t = clamp(h * 0.55, 18, 70), drop = h * 0.2, fold = t * 0.55;
      for (const side of [0, 1]) { const m = (x, y) => [side === 0 ? x : w - x, y], back = [m(fold, drop), m(-t, drop), m(-t * 0.45, drop + h / 2), m(-t, drop + h), m(fold, drop + h)], under = [m(0, h), m(fold, h), m(fold, h + drop)]; add(back, -0.18); rim(back); add(under, -0.5); rim(under); }
      const front = [[0, 0], [w, 0], [w, h], [0, h]]; add(front); for (const y of [h * 0.09, h * 0.91]) add([[0, y], [w, y]], 0.28, Math.max(1.5, edge * 0.5), false, true); rim(front);
    } else if (kind === 'card') {
      const r = Math.min(Math.min(w, h) * 0.18, 26), bar = Math.min(edge * 1.6, w * 0.2), p = round(w, h, r); add(p.map(q => [q[0], q[1] + 9]), -0.55); add(p);
      if (bar > 0) { const lean = y => { const over = clamp(r - Math.min(y, h - y), 0, r); return r - Math.sqrt(r * r - over * over); }, side = [], top = bar >= r ? 0 : r - Math.sqrt(r * r - (r - bar) * (r - bar)); for (let i = 0; i <= 24; i++) { const y = top + (h - 2 * top) * i / 24; side.push([lean(y), y]); } side.push([bar, h - top], [bar, top]); add(side, 0, 0, true); }
    } else if (kind === 'board') {
      const f = edge * 3.4, box = o => [[-o, -o], [w + o, -o], [w + o, h + o], [-o, h + o]]; if (f > 0) add(box(f), 0, 0, true); add(box(0));
      if (f > 0) { add(box(0), -0.45, Math.max(1.5, edge * 0.5)); add(box(f), -0.62, Math.max(1.5, edge * 0.45)); for (const sx of [0, 1]) for (const sy of [0, 1]) { const q = o => [sx === 0 ? -o : w + o, sy === 0 ? -o : h + o]; add([q(0), q(f)], -0.62, Math.max(1.2, edge * 0.35), false, true); } }
    } else if (kind === 'ticket') {
      const r = clamp(Math.min(w, h) * 0.17, 5, 30), mid = r * 0.62, p = [], half = Math.PI / 2, bite = (x, y, rr, from, sweep) => { for (let i = 0; i <= 8; i++) { const u = from + sweep * i / 8; p.push([x + Math.cos(u) * rr, y + Math.sin(u) * rr]); } };
      bite(w, 0, r, Math.PI, -half); bite(w, h / 2, mid, -half, -Math.PI); bite(w, h, r, -half, -half); bite(0, h, r, 0, -half); bite(0, h / 2, mid, half, -Math.PI); bite(0, 0, r, half, -half); add(p); rim(p);
      const stub = Math.min(r * 1.55, w * 0.25), dash = Math.max(5, h * 0.05), n = Math.max(1, Math.trunc((h - 2 * dash) / (2 * dash))), gap = (h - n * dash) / (n + 1); for (const x of [stub, w - stub]) for (let i = 0; i < n; i++) { const y = gap + i * (dash + gap); add([[x, y], [x, y + dash]], -0.32, Math.max(2, edge * 0.7), false, true); }
    } else if (kind === 'burst') {
      const a = w / 2, b = h / 2, n = clamp(even((w + h) / 62), 11, 34), p = [];
      for (let i = 0; i < n * 2; i++) { const u = i / (n * 2) * TAU - Math.PI / 2, k = i % 2 === 1 ? 0.80 : 0.98 + 0.09 * Math.sin(i * 2.4); p.push([a + squircle(Math.cos(u)) * a * k, b + squircle(Math.sin(u)) * b * k]); }
      add(p); rim(p);
    }
    return l;
  }
  const mix = (hex, tone) => { const to = tone < 0 ? 0 : 255, t = Math.abs(tone); return '#' + [1, 3, 5].map(i => Math.round(parseInt(hex.slice(i, i + 2), 16) * (1 - t) + to * t).toString(16).padStart(2, '0')).join(''); };
  /** Draws a capsule of w times h into a new SVG whose zero point is the corner of the body. */
  function draw(c, w, h, aim) {
    const ns = 'http://www.w3.org/2000/svg', svg = document.createElementNS(ns, 'svg'); svg.setAttribute('width', w); svg.setAttribute('height', h); svg.style.opacity = c.opacity;
    for (const x of shape(c.kind, w, h, aim, c.edgeWidth)) {
      const e = document.createElementNS(ns, x.open ? 'polyline' : 'polygon'); e.setAttribute('points', x.p.map(q => q[0].toFixed(1) + ',' + q[1].toFixed(1)).join(' ')); const col = x.edge ? c.edge : mix(c.back, x.tone);
      e.setAttribute('fill', x.line ? 'none' : col); if (x.line) { e.setAttribute('stroke', col); e.setAttribute('stroke-width', x.line); e.setAttribute('stroke-linejoin', 'round'); e.setAttribute('stroke-linecap', 'round'); } svg.append(e);
    }
    return svg;
  }
  return { shape, draw };
})();
if (typeof module !== 'undefined') module.exports = capsules;
