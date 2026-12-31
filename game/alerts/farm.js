'use strict';
// Shows the farm. Each message is 8 bytes (width, height, first row of the lower half or 0, number) followed by a JPEG.
// JPEG knows no transparency, so for a see-through picture the lower half holds how solid each point is.
const view = location.pathname === '/bottom' ? 'bottom' : 'farm'; document.documentElement.classList.add(view);
const canvas = document.getElementById('picture'), options = { alpha: true, premultipliedAlpha: true, antialias: false, depth: false, desynchronized: false };
let gl = canvas.getContext('webgl', options), place = null, plain = null, socket = null, busy = false, next = null;

function prepare() {
  const make = (type, text) => { const s = gl.createShader(type); gl.shaderSource(s, text); gl.compileShader(s); return s; }, p = gl.createProgram();
  gl.attachShader(p, make(gl.VERTEX_SHADER, 'attribute vec2 a; varying vec2 v; void main() { v = vec2(a.x, 1.0 - a.y); gl_Position = vec4(a * 2.0 - 1.0, 0.0, 1.0); }'));
  gl.attachShader(p, make(gl.FRAGMENT_SHADER, `precision highp float; varying vec2 v; uniform sampler2D t; uniform vec3 r; // height, lower half, everything
    void main() { vec3 c = texture2D(t, vec2(v.x, min(v.y * r.x, r.x - 0.5) / r.z)).rgb; if (r.y == 0.0) { gl_FragColor = vec4(c, 1.0); return; }
      float a = texture2D(t, vec2(v.x, (max(v.y * r.x, 0.5) + r.y) / r.z)).r; a = clamp((a - 0.016) / 0.968, 0.0, 1.0); gl_FragColor = vec4(min(c, vec3(a)), a); }`));
  gl.linkProgram(p); gl.useProgram(p); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([0, 0, 2, 0, 0, 2]), gl.STATIC_DRAW);
  const a = gl.getAttribLocation(p, 'a'); gl.enableVertexAttribArray(a); gl.vertexAttribPointer(a, 2, gl.FLOAT, false, 0, 0); gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
  for (const [k, x] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, k, x);
  place = gl.getUniformLocation(p, 'r');
}
if (gl) { prepare(); canvas.addEventListener('webglcontextlost', e => { e.preventDefault(); place = null; }); canvas.addEventListener('webglcontextrestored', prepare); } else plain = canvas.getContext('2d', { willReadFrequently: true });

async function draw(data) {
  const head = new DataView(data, 0, 8), w = head.getUint16(0, true), h = head.getUint16(2, true), low = head.getUint16(4, true), picture = await createImageBitmap(new Blob([new Uint8Array(data, 8)], { type: 'image/jpeg' }), { colorSpaceConversion: 'none', premultiplyAlpha: 'none' });
  if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
  if (gl && place) { gl.viewport(0, 0, w, h); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGB, gl.RGB, gl.UNSIGNED_BYTE, picture); gl.uniform3f(place, h, low, picture.height); gl.drawArrays(gl.TRIANGLES, 0, 3); }
  else if (plain) {
    // Without a graphics card in the browser. Slow, but it works.
    if (!low) plain.drawImage(picture, 0, 0); else {
      const c = new OffscreenCanvas(w, picture.height).getContext('2d', { willReadFrequently: true }); c.drawImage(picture, 0, 0); const top = c.getImageData(0, 0, w, h), below = c.getImageData(0, low, w, h).data, d = top.data;
      for (let i = 0; i < d.length; i += 4) { const a = Math.max(0, Math.min(255, (below[i] - 4) / 0.968)); d[i + 3] = a; if (a > 0) { const k = 255 / a; d[i] *= k; d[i + 1] *= k; d[i + 2] *= k; } } plain.putImageData(top, 0, 0);
    }
  }
  picture.close();
}
async function run() {
  if (busy) return; busy = true;
  while (next) { const data = next; next = null; try { await draw(data); } catch { /* a broken picture is replaced by the next one */ } shown++; }
  busy = false;
}
let shown = 0;
function connect() {
  socket = new WebSocket(`ws://${location.host}/live?view=${view}&obs=${'obsstudio' in window ? 1 : 0}`); socket.binaryType = 'arraybuffer';
  socket.onmessage = e => { if (typeof e.data === 'string') return; next = e.data; run().then(() => { if (socket.readyState === 1) socket.send('{"type":"drawn"}'); }); };
  // Ostrich Farm may be closed and started again while OBS keeps running. Until then nothing is shown.
  socket.onclose = () => { next = null; canvas.width = canvas.width; if (gl && place) { gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT); } setTimeout(connect, 1500); };
}
connect();
