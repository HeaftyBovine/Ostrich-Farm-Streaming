shader_type canvas_item;
render_mode unshaded, blend_mix;
// One transition per world. "k" rises from 0 to 1 while the old world is covered and falls again to show the new one.
// At k = 1 every effect hides the picture completely; the world is exchanged at that moment.

uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear;
uniform int kind = 0;
uniform float t = 0.0;
uniform float aspect = 1.777;

const float TAU2 = 6.2831853;
float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f); return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
float fbm(vec2 p) { float s = 0.0, a = 0.5; for (int i = 0; i < 4; i++) { s += a * noise(p); p = p * 2.03 + 7.1; a *= 0.5; } return s; }
mat2 rot(float a) { float c = cos(a), s = sin(a); return mat2(vec2(c, s), vec2(-s, c)); }
float heart(vec2 p) { p.y = -p.y; p.x = abs(p.x); p.y += 0.45; if (p.y + p.x > 1.0) return length(p - vec2(0.25, 0.75)) - 0.35355; vec2 a = p - vec2(0.0, 1.0), b = p - 0.5 * max(p.x + p.y, 0.0); return sqrt(min(dot(a, a), dot(b, b))) * sign(p.x - p.y); }
float star(vec2 p, float n, float m) { float an = PI / n, en = PI / m, bn = mod(atan(p.x, -p.y), 2.0 * an) - an; vec2 acs = vec2(cos(an), sin(an)), ecs = vec2(cos(en), sin(en)); p = length(p) * vec2(cos(bn), abs(sin(bn))); p -= acs; p += ecs * clamp(-dot(p, ecs), 0.0, acs.y / ecs.y); return length(p) * sign(p.x); }
float bat(vec2 p) { p.x = abs(p.x); float w = max(abs(p.y + 0.25 * p.x * p.x - 0.05) - 0.22 * (1.0 - p.x), p.x - 1.0); w = max(w, -(length(p - vec2(0.38, 0.30)) - 0.17)); w = max(w, -(length(p - vec2(0.76, 0.24)) - 0.15)); return min(min(w, length(p * vec2(1.4, 1.0)) - 0.20), max(abs(p.x - 0.07) - 0.045, abs(p.y + 0.22) - 0.08)); }
vec3 planks(vec2 p, vec3 c, float n) { float i = floor(p.x * n), f = fract(p.x * n); return c * (0.86 + 0.24 * hash(vec2(i, 3.0))) * (0.92 + 0.12 * noise(vec2(p.x * n * 6.0, p.y * 5.0))) * smoothstep(0.0, 0.05, min(f, 1.0 - f) + 0.012); }

const vec4 none = vec4(0.0);

vec4 world_0(vec2 uv, vec2 p, float k, bool leaving) { // Farm: barn doors
	
	float d = abs(p.x) / aspect, x = d - (1.0 - k) * 1.02; if (x < 0.0) return none;
	vec2 q = vec2(x, uv.y); vec3 c = planks(q, vec3(0.66, 0.20, 0.15), 9.0); float e = min(min(x, abs(1.0 - x)), min(uv.y, 1.0 - uv.y) * 0.6);
	float br = min(abs(x - uv.y), abs(x - (1.0 - uv.y))); if (e < 0.045 || br < 0.035) c = vec3(0.94, 0.90, 0.82) * (0.93 + 0.1 * noise(q * 60.0)); return vec4(c * smoothstep(0.0, 0.01, x), 1.0);
}

vec4 world_1(vec2 uv, vec2 p, float k, bool leaving) { // Western: a sandstorm rolls through
	float sweep = leaving ? 1.0 - k : k; 
	float n = fbm(vec2(p.x * 1.6 - t * 9.0, p.y * 3.0)), e = uv.x + (n - 0.5) * 0.55, m = leaving ? smoothstep(sweep * 1.8 - 0.55, sweep * 1.8 - 0.25, e) : smoothstep(sweep * 1.8 - 0.25, sweep * 1.8 - 0.55, e);
	vec3 c = mix(vec3(0.72, 0.48, 0.26), vec3(0.95, 0.76, 0.50), fbm(vec2(p.x * 3.0 - t * 16.0, p.y * 7.0))); return vec4(c, clamp(m * 1.15, 0.0, 1.0));
}

vec4 world_2(vec2 uv, vec2 p, float k, bool leaving) { // Horror: blood runs down, eyes open in the dark
	float sweep = leaving ? 1.0 - k : k; 
	float n = noise(vec2(uv.x * 9.0, 1.0)) * 0.30 + noise(vec2(uv.x * 34.0, 5.0)) * 0.16, h = sweep * 1.55 - n; float d = leaving ? uv.y - h : h - uv.y; if (d < 0.0) return none;
	vec3 c = mix(vec3(0.16, 0.0, 0.02), vec3(0.45, 0.02, 0.03), noise(vec2(uv.x * 34.0, uv.y * 1.5))); c += smoothstep(0.03, 0.0, d) * vec3(0.5, 0.08, 0.08); float open = smoothstep(0.93, 1.0, k); vec2 q = vec2(abs(p.x) - 0.34, p.y + p.x * sign(p.x) * 0.0); q *= rot(-0.35);
	float eye = smoothstep(0.02, 0.0, abs(q.y) - 0.09 * open * (1.0 - pow(abs(q.x) / 0.22, 2.0))) * step(abs(q.x), 0.22) * step(0.01, open); c = mix(c, vec3(1.0, 0.75, 0.1), eye); c = mix(c, vec3(0.05, 0.0, 0.0), eye * smoothstep(0.035, 0.025, abs(q.x))); return vec4(c, 1.0);
}

vec4 world_3(vec2 uv, vec2 p, float k, bool leaving) { // Sci-Fi: jump to hyperspace
	float r = length(p); float a = atan(p.y, p.x); 
	vec2 s = uv; for (int i = 0; i < 1; i++) s = 0.5 + (uv - 0.5) * (1.0 - 0.55 * k); vec3 c = vec3(0.0); for (int i = 0; i < 8; i++) c += texture(screen, 0.5 + (s - 0.5) * (1.0 - 0.05 * k * float(i))).rgb / 8.0;
	float lane = floor(a / TAU2 * 220.0), h = hash(vec2(lane, 1.0)), z = fract(h * 7.0 + t * (3.0 + 5.0 * h) - log(r + 0.03) * 0.5), st = step(0.45, h) * smoothstep(0.0, 0.5, z) * smoothstep(1.0, 0.8, z) * smoothstep(0.02, 0.4, r); vec3 l = mix(vec3(0.4, 0.75, 1.0), vec3(1.0), hash(vec2(lane, 2.0)));
	vec3 tun = mix(vec3(0.02, 0.03, 0.12), vec3(0.18, 0.35, 0.85), smoothstep(0.0, 1.4, r) * 0.6) + l * st * 1.3 + vec3(0.8, 0.95, 1.0) * smoothstep(0.28, 0.0, r); return vec4(mix(c + l * st * k * 1.6, tun, smoothstep(0.45, 0.92, k)), 1.0);
}

vec4 world_4(vec2 uv, vec2 p, float k, bool leaving) { // Cyberpunk: the signal breaks up
	
	float f = floor(t * 60.0), row = floor(uv.y * 26.0), j = (hash(vec2(row, f)) - 0.5) * 0.35 * k * step(0.45, hash(vec2(row, f + 9.0))); vec2 u = vec2(uv.x + j, uv.y); float s = 0.03 * k; vec3 c = vec3(texture(screen, u + vec2(s, 0.0)).r, texture(screen, u).g, texture(screen, u - vec2(s, 0.0)).b);
	vec2 b = floor(vec2(uv.x * 22.0 + hash(vec2(row, 1.0)) * 5.0, uv.y * 26.0)); float h = hash(b + 3.0); if (h < smoothstep(0.25, 0.97, k) * 1.02) { vec3 n = h * 7.0 - floor(h * 7.0) < 0.12 ? vec3(1.0, 0.18, 0.6) : fract(h * 13.0) < 0.12 ? vec3(0.13, 0.9, 1.0) : vec3(0.05, 0.05, 0.12); vec2 g = fract(vec2(uv.x * 88.0, uv.y * 104.0)); c = n + vec3(0.1, 0.8, 0.6) * 0.35 * step(0.55, hash(floor(vec2(uv.x * 88.0, uv.y * 104.0)) + f)) * step(0.2, g.x) * step(0.3, g.y) * step(length(n), 0.3); }
	return vec4(c * (0.88 + 0.12 * sin(uv.y * 900.0)), 1.0);
}

vec4 world_5(vec2 uv, vec2 p, float k, bool leaving) { // Magic: a portal swirls open
	float r = length(p); float a = atan(p.y, p.x); float far = length(vec2(aspect, 1.0)); 
	float R = (leaving ? 1.0 - k : k) * far * 1.15, w = a + 3.0 * k * exp(-abs(r - R) * 2.0) + t * 4.0, n = fbm(vec2(cos(w), sin(w)) * 1.7 + r * 1.5 + 9.0), e = r + (n - 0.5) * 0.25; bool inside = leaving ? e > R : e < R; float rim = exp(-abs(e - R) * 9.0) * smoothstep(0.0, 0.1, k);
	vec3 deep = mix(vec3(0.10, 0.04, 0.26), vec3(0.42, 0.22, 0.80), fbm(vec2(cos(w), sin(w)) * (2.2 + r * 1.2) + vec2(r * 2.0 - t * 5.0, 7.0))); vec2 g = p * 14.0 * rot(t * 2.0); deep += vec3(1.0, 0.9, 0.6) * smoothstep(0.10, 0.0, length(fract(g) - 0.5 - 0.3 * (vec2(hash(floor(g)), hash(floor(g) + 4.0)) - 0.5))) * step(0.72, hash(floor(g) + 8.0));
	vec3 gold = vec3(1.0, 0.82, 0.45) * rim * 1.6; if (inside) return vec4(deep + gold, 1.0); return vec4(gold, clamp(rim * 1.2, 0.0, 1.0));
}

vec4 world_6(vec2 uv, vec2 p, float k, bool leaving) { // Kingdom: the castle gate drops
	
	float drop = k < 0.999 ? k * 1.12 : 1.12, y = uv.y - drop + 1.12, tooth = 0.09 * abs(fract(uv.x * 9.0) - 0.5) * 2.0; if (uv.y > drop - tooth) return none;
	vec3 c = planks(vec2(uv.x, y), vec3(0.42, 0.28, 0.17), 14.0); float bx = abs(fract(uv.x * 9.0) - 0.5), by = abs(fract(y * 5.0 * 1.0) - 0.5); if (uv.y > drop - 0.10 || by > 0.42 || bx < 0.07) c = vec3(0.24, 0.25, 0.28) * (0.9 + 0.3 * noise(vec2(uv.x, y) * 40.0)) * (0.8 + 0.5 * smoothstep(0.07, 0.0, bx)); vec2 rv = vec2((fract(uv.x * 9.0) - 0.5) * aspect / 9.0, (fract(y * 5.0) - 1.0 + step(fract(y * 5.0), 0.5)) / 5.0); if (length(rv) < 0.020) c = vec3(0.55, 0.57, 0.62); return vec4(c, 1.0);
}

vec4 world_7(vec2 uv, vec2 p, float k, bool leaving) { // Post-apocalypse: the picture burns away
	float r = length(p); 
	float n = fbm(p * 3.5 + 11.0) * 0.8 + r * 0.35, e = leaving ? n - (1.0 - k) * 1.35 : k * 1.35 - (1.15 - n); vec3 ash = vec3(0.09, 0.075, 0.065) * (0.7 + 0.7 * fbm(p * 18.0)); float g = exp(-abs(e) * 26.0);
	vec3 fire = mix(vec3(1.0, 0.25, 0.02), vec3(1.0, 0.85, 0.35), smoothstep(0.5, 1.0, g)) * g * 1.5; if (e > 0.0) return vec4(ash + fire + vec3(0.9, 0.3, 0.05) * step(0.985, hash(floor(p * 90.0) + floor(t * 40.0))) * 0.7, 1.0); return vec4(fire + vec3(0.12, 0.07, 0.03) * smoothstep(-0.2, 0.0, e), max(smoothstep(-0.16, 0.0, e) * 0.85, g)) * step(0.001, k);
}

vec4 world_8(vec2 uv, vec2 p, float k, bool leaving) { // Pirate: a wave breaks over the picture
	
	float h = k * 1.35 - 0.12, w = 0.05 * sin(p.x * 3.0 + t * 14.0) + 0.03 * sin(p.x * 7.0 - t * 20.0) + 0.05 * noise(vec2(p.x * 5.0 + t * 8.0, 2.0)), y = 1.0 - uv.y, d = h + w - y; if (d < 0.0) return none;
	vec3 c = mix(vec3(0.10, 0.62, 0.72), vec3(0.02, 0.20, 0.42), clamp(d * 1.1, 0.0, 1.0)); c += 0.12 * smoothstep(0.55, 0.75, noise(vec2(p.x * 4.0 + t * 5.0, p.y * 14.0))); float foam = smoothstep(0.10, 0.0, d - 0.05 * noise(vec2(p.x * 22.0, t * 25.0))); c = mix(c, vec3(0.97, 1.0, 1.0), foam); vec2 g = vec2(p.x * 9.0, p.y * 9.0 + t * 22.0); c += 0.35 * smoothstep(0.06, 0.0, abs(length(fract(g) - 0.5) - 0.16 * hash(floor(g)))) * step(0.7, hash(floor(g) + 3.0)); return vec4(c, 1.0);
}

vec4 world_9(vec2 uv, vec2 p, float k, bool leaving) { // Samurai: one cut splits the picture
	
	vec2 n = normalize(vec2(0.55, 1.0)), tg = vec2(n.y, -n.x); float cutt = smoothstep(0.0, 0.16, k), open = smoothstep(0.16, 1.0, k), d = dot(p, n), side = sign(d), gap = open * open * 1.9; if (abs(d) > gap) { vec2 q = p - n * side * gap; q -= tg * side * open * 0.25; vec2 u = vec2(q.x / aspect, q.y) * 0.5 + 0.5; vec3 c = textureLod(screen, clamp(u, 0.0, 1.0), 0.0).rgb; float line = smoothstep(0.02, 0.0, abs(d) - gap) * step(dot(p, tg), -2.1 + cutt * 4.6) * step(0.0001, k); return vec4(mix(c, vec3(1.0), line), 1.0); }
	vec3 c = vec3(0.96, 0.93, 0.86) * (0.95 + 0.07 * noise(p * 60.0)); vec2 g = p * 2.3 + vec2(t * 1.5, -t * 2.0), id = floor(g), m = fract(g) - 0.5; float h = hash(id), s = 0.13 + 0.16 * hash(id + 5.0); m = rot(h * 6.0 + t * 4.0) * (m - 0.2 * (vec2(h, hash(id + 2.0)) - 0.5)); if (h > 0.45 && length(m) < s * (0.72 + 0.28 * cos(atan(m.y, m.x) * 5.0))) c = length(m) < s * 0.22 ? vec3(0.85, 0.25, 0.35) : mix(vec3(0.98, 0.72, 0.80), vec3(0.94, 0.50, 0.63), hash(id + 9.0)); float br = abs(d + 0.05 * noise(vec2(dot(p, tg) * 4.0, 1.0)) - 0.0); c = mix(c, vec3(0.08, 0.07, 0.09), smoothstep(0.10, 0.06, br + 0.05 * noise(vec2(dot(p, tg) * 9.0, d * 60.0)))); return vec4(c, 1.0);
}

vec4 world_10(vec2 uv, vec2 p, float k, bool leaving) { // Arcade: pixels grow, then blocks fall into place
	
	float n = floor(mix(240.0, 14.0, smoothstep(0.0, 0.6, k))); vec2 g = vec2(n * aspect, n), u = (floor(uv * g) + 0.5) / g; vec3 c = textureLod(screen, u, 0.0).rgb; c = floor(c * 6.0 + 0.5) / 6.0;
	vec2 b = floor(vec2(uv.x * 16.0, uv.y * 9.0)); float o = (8.0 - b.y) / 9.0 * 0.75 + hash(b) * 0.22; if (o < (k - 0.35) / 0.62) { int i = int(hash(b + 7.0) * 6.99); vec3 q[7] = vec3[](vec3(1.0, 0.30, 0.37), vec3(1.0, 0.71, 0.18), vec3(1.0, 0.91, 0.29), vec3(0.29, 0.89, 0.42), vec3(0.25, 0.77, 1.0), vec3(0.61, 0.42, 1.0), vec3(1.0, 0.48, 0.85)); vec2 f = fract(vec2(uv.x * 16.0, uv.y * 9.0)); c = q[i] * (f.x < 0.1 || f.y < 0.1 ? 1.3 : f.x > 0.9 || f.y > 0.9 ? 0.6 : 1.0); } return vec4(c, 1.0);
}

vec4 world_11(vec2 uv, vec2 p, float k, bool leaving) { // New Year: the clock strikes twelve
	float r = length(p); 
	float w = fract((atan(p.x, -p.y)) / TAU2 + 1.0), e = leaving ? w - (1.0 - k) : k - w; bool on = k > 0.999 || e > 0.0; if (!on) return none; vec3 c = mix(vec3(0.05, 0.07, 0.22), vec3(0.13, 0.17, 0.42), 1.0 - r * 0.6); float ring = smoothstep(0.012, 0.0, abs(r - 0.86)); float tick = step(abs(fract(w * 12.0 + 0.5) - 0.5) * r, 0.028) * step(0.72, r) * step(r, 0.82); c = mix(c, vec3(1.0, 0.83, 0.38), clamp(ring + tick, 0.0, 1.0));
	float hand = step(abs(e) * r * TAU2, 0.022) * step(r, 0.78); c = mix(c, vec3(1.0), hand); vec2 g = p * 11.0 + vec2(0.0, -t * 9.0); vec2 id = floor(g); if (hash(id) > 0.72 && length((fract(g) - 0.5) * vec2(1.0, 1.8)) < 0.16) c = mix(vec3(1.0, 0.5, 0.85), vec3(0.5, 0.9, 1.0), hash(id + 2.0)); return vec4(c, 1.0);
}

vec4 world_12(vec2 uv, vec2 p, float k, bool leaving) { // Lunar New Year: a red fan unfolds
	
	vec2 q = vec2(p.x, 1.25 - p.y); float R = length(q), w = abs(atan(q.x, q.y)) / 1.75; if (w > k * 1.02) return none; float f = fract(w * 11.0); vec3 c = mix(vec3(0.62, 0.05, 0.06), vec3(0.90, 0.16, 0.13), abs(f - 0.5) * 2.0); if (abs(fract(R * 2.6) - 0.5) < 0.035 || w > k * 1.02 - 0.012) c = vec3(1.0, 0.80, 0.30); vec2 g = vec2(w * 11.0, R * 2.6); vec2 m = fract(g) - 0.5; float fl = length(m * vec2(0.8, 1.0)) - 0.13 - 0.05 * cos(atan(m.y, m.x) * 5.0); if (fl < 0.0) c = vec3(1.0, 0.80, 0.30); return vec4(c, 1.0);
}

vec4 world_13(vec2 uv, vec2 p, float k, bool leaving) { // Valentine's: a heart closes
	
	float s = (1.0 - k) * 3.4; float d = s < 0.001 ? 1.0 : heart(p / max(s, 0.001)) * s; if (d < 0.0) return none; vec2 g = p * 4.0 + vec2(0.0, t * 3.0); g.x += 0.5 * step(1.0, mod(g.y, 2.0)); vec3 c = mix(vec3(0.90, 0.22, 0.40), vec3(0.98, 0.45, 0.58), smoothstep(0.0, 1.5, d)); if (heart((fract(g) - 0.5) * 2.6) < 0.0) c = mix(c, vec3(1.0, 0.85, 0.90), 0.55); c = mix(c, vec3(1.0), smoothstep(0.05, 0.03, d)); return vec4(c, 1.0);
}

vec4 world_14(vec2 uv, vec2 p, float k, bool leaving) { // Mardi Gras: harlequin diamonds
	
	vec2 g = vec2(p.x * 3.2, p.y * 1.9), h = vec2(g.x + g.y, g.x - g.y), id = floor(h), f = abs(fract(h) - 0.5); float o = clamp((id.x + id.y) * 0.06 + 0.5, 0.0, 1.0), s = clamp(k * 1.9 - o * 0.9, 0.0, 1.0); if (max(f.x, f.y) > s * 0.51) return none; int i = int(mod(id.x + id.y * 2.0 + 300.0, 3.0)); vec3 c = i == 0 ? vec3(0.45, 0.16, 0.66) : i == 1 ? vec3(0.13, 0.62, 0.32) : vec3(0.95, 0.74, 0.20); c *= 0.9 + 0.25 * (0.5 - max(f.x, f.y)); if (max(f.x, f.y) > s * 0.51 - 0.035) c = vec3(1.0, 0.88, 0.5); return vec4(c, 1.0);
}

vec4 world_15(vec2 uv, vec2 p, float k, bool leaving) { // St. Patrick's: a rainbow sweeps over
	float sweep = leaving ? 1.0 - k : k; 
	vec2 q = vec2(p.x + aspect * 1.05, p.y - 1.15); float R = length(q), F = sweep * 5.6, d = leaving ? R - F + 1.0 : F - R; if (d < 0.0) return none; float b = d / 0.16; vec3 c = b < 6.0 ? (b < 1.0 ? vec3(0.91, 0.27, 0.24) : b < 2.0 ? vec3(0.96, 0.60, 0.18) : b < 3.0 ? vec3(1.0, 0.88, 0.29) : b < 4.0 ? vec3(0.27, 0.76, 0.35) : b < 5.0 ? vec3(0.25, 0.56, 0.88) : vec3(0.48, 0.31, 0.82)) : vec3(0.13, 0.50, 0.24); if (b >= 6.0) { vec2 g = p * 3.5; vec2 m = fract(g) - 0.5; float cl = 9.0; for (int i = 0; i < 3; i++) { vec2 z = m * rot(float(i) * TAU2 / 3.0); cl = min(cl, heart((z + vec2(0.0, 0.17)) * 5.5) / 5.5); } if (cl < 0.0) c = vec3(0.24, 0.68, 0.35); } return vec4(c, 1.0);
}

vec4 world_16(vec2 uv, vec2 p, float k, bool leaving) { // Easter: an eggshell closes and cracks open
	
	float z = 0.10 * abs(fract(uv.x * 7.0) * 2.0 - 1.0) - 0.05, gap = (1.0 - k) * 1.15, d = abs(p.y + z * 2.0) - gap; if (d < 0.0) return none; float y = p.y + sign(p.y + z * 2.0) * (k - 1.0) * 1.15; vec3 q[4] = vec3[](vec3(1.0, 0.66, 0.79), vec3(1.0, 0.93, 0.62), vec3(0.66, 0.89, 1.0), vec3(0.79, 0.95, 0.68)); float b = y * 3.2 + 8.0 + 0.16 * sin(p.x * 9.0) * step(1.0, mod(floor(y * 1.6 + 8.0), 2.0)); vec3 c = q[int(mod(floor(b), 4.0))]; if (abs(fract(b) - 0.5) < 0.12 && fract(p.x * 5.0) < 0.5) c = vec3(1.0); c = mix(vec3(0.99, 0.97, 0.92), c, smoothstep(0.02, 0.04, d)); return vec4(c, 1.0);
}

vec4 world_17(vec2 uv, vec2 p, float k, bool leaving) { // Eid: the crescent moon rises
	float r = length(p); float far = length(vec2(aspect, 1.0)); 
	float R = (1.0 - k) * far * 1.1, d = r - R; if (d < 0.0) return none; vec3 c = mix(vec3(0.04, 0.14, 0.24), vec3(0.06, 0.32, 0.36), uv.y); vec2 g = fract(p * 3.0) - 0.5; float s = min(abs(star(g * 2.5, 8.0, 3.0)), abs(length(g) - 0.46)); c = mix(c, vec3(0.75, 0.62, 0.30), smoothstep(0.06, 0.03, s) * 0.55); float sm = smoothstep(0.55, 0.95, k) * 0.46, m = max(length(p) - sm, -(length(p - vec2(sm * 0.42, -sm * 0.12)) - sm * 0.82)); if (m < 0.0 || (sm > 0.1 && star((p - vec2(sm * 0.42, -sm * 0.1)) / (sm * 0.30), 5.0, 3.0) < 0.0)) c = vec3(1.0, 0.86, 0.45); c = mix(c, vec3(1.0, 0.86, 0.45), smoothstep(0.03, 0.015, d)); return vec4(c, 1.0);
}

vec4 world_18(vec2 uv, vec2 p, float k, bool leaving) { // Fourth of July: fireworks fill the sky
	
	vec3 c = vec3(0.0); bool on = false; for (int i = 0; i < 12; i++) { float h = float(i); vec2 o = vec2((hash(vec2(h, 1.0)) * 2.0 - 1.0) * aspect, hash(vec2(h, 2.0)) * 2.0 - 1.0); float st = h * 0.045, R = max(0.0, k * 1.25 - st) * 1.75; vec2 q = p - o; float d = length(q), w = 1.0 + 0.10 * cos(atan(q.y, q.x) * 18.0); if (d < R * w) { on = true; c = i % 3 == 0 ? vec3(0.72, 0.13, 0.17) : i % 3 == 1 ? vec3(0.95, 0.95, 0.98) : vec3(0.14, 0.22, 0.55); c *= 0.75 + 0.35 * step(0.5, fract(atan(q.y, q.x) / TAU2 * 18.0)); if (d > R * w - 0.03) c = vec3(1.0, 0.92, 0.6); } } if (!on && k > 0.99) { on = true; c = vec3(0.14, 0.22, 0.55); } return on ? vec4(c, 1.0) : none;
}

vec4 world_19(vec2 uv, vec2 p, float k, bool leaving) { // Halloween: a swarm of bats
	float r = length(p); 
	float cover = smoothstep(0.55, 0.98, k); vec3 c = vec3(0.0); float al = 0.0; for (int L = 0; L < 3; L++) { float f = 1.6 + float(L) * 1.3; vec2 g = p * f + vec2(t * (3.0 + float(L)), float(L) * 3.7 + t); g.x += hash(vec2(floor(g.y), float(L))) * 7.0; vec2 id = floor(g), q = (fract(g) - 0.5) * 2.0; float h = hash(id + float(L) * 9.0), s = clamp(k * 2.3 - h * 1.1, 0.0, 1.0) * 1.05; if (s > 0.02) { q += (vec2(hash(id + 4.0), hash(id + 6.0)) - 0.5) * 0.5; q.y += 0.18 * abs(q.x) * sin(t * 60.0 + h * 9.0); if (bat(q / s) < 0.0) al = 1.0; } } c = vec3(0.06, 0.04, 0.10); vec3 sky = mix(vec3(0.85, 0.38, 0.12), vec3(0.16, 0.07, 0.24), smoothstep(0.2, 1.7, r)); if (r < 0.62) sky = vec3(1.0, 0.86, 0.55) * (0.92 + 0.1 * noise(p * 6.0)); if (bat(p * 1.9 - vec2(0.0, 0.1)) < 0.0) sky = vec3(0.06, 0.04, 0.10); if (al > 0.5) return vec4(c, 1.0); return vec4(sky, cover);
}

vec4 world_20(vec2 uv, vec2 p, float k, bool leaving) { // Day of the Dead: papel picado drops in rows
	
	float row = floor(uv.y * 5.0), y = fract(uv.y * 5.0), o = row * 0.13, s = clamp(k * 1.9 - o, 0.0, 1.0) * 1.03; float fr = 0.05 * abs(fract(uv.x * 24.0) - 0.5) * 2.0; if (y > s - fr * step(s, 1.02)) return none; vec3 q[5] = vec3[](vec3(0.93, 0.28, 0.56), vec3(1.0, 0.62, 0.15), vec3(0.18, 0.66, 0.74), vec3(0.52, 0.27, 0.68), vec3(0.50, 0.76, 0.24)); float col = floor(uv.x * 8.0 + row * 0.5); vec3 c = q[int(mod(col + row * 2.0, 5.0))]; vec2 m = vec2(fract(uv.x * 8.0 + row * 0.5) - 0.5, y - 0.5) * vec2(aspect / 8.0 * 5.0, 1.0); float fl = length(m) - 0.20 - 0.07 * cos(atan(m.y, m.x) * 6.0), hole = max(-abs(fl) + 0.028, -1.0); bool cut = abs(fl) < 0.022 || length(m) < 0.07 || (abs(y - 0.12) < 0.03 && fract(uv.x * 40.0) < 0.5); float shut = smoothstep(0.90, 0.99, k); if (cut) { if (shut < 0.02) return none; return vec4(c * 0.55, shut); } return vec4(c, 1.0);
}

vec4 world_21(vec2 uv, vec2 p, float k, bool leaving) { // Diwali: a rangoli blooms
	float r = length(p); float a = atan(p.y, p.x); float far = length(vec2(aspect, 1.0)); 
	float w = a + t * 1.6, F = k * far * 1.45, e = r / (0.86 + 0.14 * cos(w * 12.0)); if (e > F) return none; vec3 q[5] = vec3[](vec3(0.95, 0.28, 0.52), vec3(1.0, 0.72, 0.20), vec3(0.20, 0.66, 0.60), vec3(0.98, 0.45, 0.20), vec3(0.45, 0.22, 0.62)); float b = e * 5.0; vec3 c = q[int(mod(floor(b), 5.0))]; float pet = abs(fract(w / TAU2 * (floor(b) + 2.0) * 6.0) - 0.5), f = fract(b); if (f > 0.25 + pet * 0.9) c = q[int(mod(floor(b) + 2.0, 5.0))]; if (abs(f - 0.12) < 0.05 && fract(w / TAU2 * (floor(b) + 2.0) * 12.0) < 0.45) c = vec3(1.0, 0.96, 0.85); c = mix(c, vec3(1.0, 0.95, 0.7), smoothstep(0.06, 0.0, F - e)); return vec4(c, 1.0);
}

vec4 world_22(vec2 uv, vec2 p, float k, bool leaving) { // Thanksgiving: autumn leaves pile up
	
	vec3 c = vec3(0.45, 0.24, 0.10); float al = k > 0.985 ? 1.0 : 0.0; for (int L = 0; L < 6; L++) { float f = 2.4 + 0.55 * float(L); vec2 g = p * f + vec2(float(L) * 1.7 + 0.4 * sin(t * 6.0 + float(L)), float(L) * 2.3 - (1.0 - k) * 2.0); vec2 id = floor(g); float h = hash(id + float(L) * 5.0); if (h < k * 1.25 - 0.05 * float(L)) { vec2 q = (fract(g) - 0.5) * rot(h * 30.0 + t * 3.0) * 1.55; float w = 0.42 * (1.0 - q.y * q.y * 1.6) * (0.72 + 0.28 * abs(cos(q.y * 9.0))); if (abs(q.x) < w && abs(q.y) < 0.75) { al = 1.0; float z = hash(id + 11.0); c = z < 0.3 ? vec3(0.85, 0.38, 0.14) : z < 0.55 ? vec3(0.92, 0.64, 0.18) : z < 0.8 ? vec3(0.68, 0.22, 0.12) : vec3(0.80, 0.50, 0.16); c *= 0.85 + 0.25 * smoothstep(0.0, 0.05, abs(q.x)) ; } } } return al > 0.5 ? vec4(c, 1.0) : none;
}

vec4 world_23(vec2 uv, vec2 p, float k, bool leaving) { // Hanukkah: nine candles rise and are lit
	
	float i = floor(uv.x * 9.0), x = fract(uv.x * 9.0) - 0.5, o = abs(i - 4.0) * 0.10, s = clamp(k * 1.5 - o, 0.0, 1.12), y = 1.0 - uv.y; vec3 c = mod(i, 2.0) < 1.0 ? vec3(0.17, 0.36, 0.75) : vec3(0.92, 0.95, 1.0); c *= 0.82 + 0.25 * (1.0 - 4.0 * x * x); float h = s * 1.0; if (y < h) return vec4(c, 1.0); vec2 q = vec2(x * aspect / 9.0 * 9.0 * 0.2, y - h); float fl = length(q * vec2(1.6, 0.75) - vec2(0.0, 0.045)) - 0.05; if (fl < 0.0 && s > 0.02) return vec4(mix(vec3(1.0, 0.65, 0.2), vec3(1.0, 0.97, 0.75), smoothstep(0.0, -0.04, fl)), 1.0); return none;
}

vec4 world_24(vec2 uv, vec2 p, float k, bool leaving) { // Christmas: the picture is gift-wrapped
	
	float d = max(abs(p.x) / aspect, abs(p.y)), e = max(d, 0.0) - (1.0 - k) * 1.02, tri = abs(p.x) / aspect > abs(p.y) ? 1.0 : 0.0; float rb = min(abs(p.x), abs(p.y)); bool bow = false; float bs = smoothstep(0.8, 1.0, k) * 0.42; if (bs > 0.02) { vec2 q = vec2(abs(p.x), p.y + 0.02) / bs; bow = length((q - vec2(0.62, -0.18)) * rot(0.4) * vec2(1.0, 1.9)) < 0.62 || length(q) < 0.24 || (abs(q.x - 0.30 - q.y * 0.35) < 0.15 && q.y > 0.0 && q.y < 1.1); } if (e < 0.0 && !bow) return none; vec2 g = p * 4.5; vec2 id = floor(g), f = fract(g) - 0.5; vec3 c = vec3(0.76, 0.13, 0.15) * (tri > 0.5 ? 0.93 : 1.0); float an = atan(f.y, f.x); if (length(f) < 0.26 && (abs(sin(an * 3.0)) < 0.26)) c = vec3(0.98, 0.86, 0.86); if (rb < 0.10) c = vec3(1.0, 0.84, 0.42) * (0.85 + 0.2 * smoothstep(0.10, 0.0, rb)); if (bow) c = vec3(1.0, 0.80, 0.34) * (0.80 + 0.35 * noise(p * 9.0)); c *= 0.80 + 0.20 * smoothstep(0.0, 0.06, e + (bow ? 1.0 : 0.0)); return vec4(c, 1.0);
}

vec4 world_27(vec2 uv, vec2 p, float k, bool leaving) { // Zoo: zebra stripes grow until nothing is left between them
	vec2 q = p * rot(0.35); q.y += 0.16 * sin(q.x * 2.3 + 1.0) + 0.07 * sin(q.x * 5.1) + 0.05 * noise(q * 3.0); float s = q.y * 4.2, id = floor(s), f = abs(fract(s) - 0.5) * 2.0;
	float late = 0.30 * hash(vec2(id, 4.0)), side = hash(vec2(id, 9.0)) < 0.5 ? uv.x : 1.0 - uv.x, g = clamp((k * 1.75 - late - side * 0.45), 0.0, 1.0); // each stripe comes from its own side and gets thicker
	float w = g * 1.04; if (f > w) return none; float ink = 0.52 + 0.10 * sin(q.x * 7.0 + id * 2.0); vec3 c = f < ink ? vec3(0.11, 0.10, 0.09) : vec3(0.97, 0.95, 0.89); return vec4(c * (0.95 + 0.07 * noise(q * vec2(9.0, 60.0))), smoothstep(0.0, 0.02, w - f + step(0.999, g)));
}

vec4 world_26(vec2 uv, vec2 p, float k, bool leaving) { // Pizza: eight slices slide together, and apart again
	float turn = 0.25 * (1.0 - k); vec2 r = p * rot(turn); float w = TAU2 / 8.0, base = floor(atan(r.y, r.x) / w); float away = (1.0 - k) * (1.0 - k) * 1.2 + (1.0 - k) * 1.9;
	for (int i = -1; i <= 1; i++) {
		float id = base + float(i), mid = (id + 0.5) * w; vec2 d = vec2(cos(mid), sin(mid)), q = r - d * away; float a = atan(dot(q, vec2(-d.y, d.x)), dot(q, d)); if (abs(a) > w * 0.5 + 0.002) continue; float l = length(q);
		vec3 c = mix(vec3(0.93, 0.72, 0.28), vec3(0.99, 0.87, 0.52), fbm(q * 5.0 + 3.0)); c = mix(c, vec3(0.80, 0.42, 0.16), smoothstep(0.62, 0.80, noise(q * 8.0)) * 0.45);
		vec2 g = q * 2.6, n = floor(g), f = fract(g) - 0.5 - 0.22 * (vec2(hash(n), hash(n + 7.0)) - 0.5); float e = length(f); if (hash(n + 2.0) < 0.36) { float ring = abs(e - 0.20) - 0.095; vec3 y = fract(atan(f.y, f.x) / TAU2 * 9.0) < 0.12 ? vec3(0.93, 0.60, 0.05) : vec3(1.0, 0.78, 0.10); c = mix(c, vec3(0.80, 0.48, 0.05), smoothstep(0.03, 0.0, ring)); c = mix(c, y, smoothstep(0.004, -0.010, ring)); }
		else if (hash(n + 2.0) < 0.62) { c = mix(c, vec3(0.62, 0.15, 0.10) * (0.85 + 0.35 * noise(q * 30.0)), smoothstep(0.30, 0.285, e)); c = mix(c, vec3(0.42, 0.08, 0.06), smoothstep(0.03, 0.0, abs(e - 0.285)) * 0.8); }
		else if (hash(n + 5.0) < 0.6) { vec2 b = f * rot(hash(n) * 6.0); float m = abs(b.x) - 0.17 * (1.0 - pow(abs(b.y) / 0.34, 2.0)); if (abs(b.y) < 0.34) c = mix(c, vec3(0.22, 0.48, 0.18) * (0.8 + 0.5 * smoothstep(0.0, 0.03, abs(b.x))), smoothstep(0.012, 0.0, m)); }
		float s = smoothstep(1.66, 1.72, l + 0.03 * noise(vec2(a * 20.0, id))); c = mix(c, vec3(0.70, 0.16, 0.09), smoothstep(1.58, 1.64, l) * (1.0 - s)); c = mix(c, mix(vec3(0.86, 0.58, 0.28), vec3(0.58, 0.32, 0.12), noise(q * 9.0) * 0.8), s);
		float edge = (w * 0.5 - abs(a)) * l; return vec4(c * mix(1.0, 0.62 + 0.38 * smoothstep(0.0, 0.03, edge), smoothstep(0.0, 0.02, l)), 1.0);
	}
	return none;
}

vec4 world_25(vec2 uv, vec2 p, float k, bool leaving) { // Kwanzaa: woven strips slide in
	
	float hx = floor(uv.x * 14.0), hy = floor(uv.y * 8.0), over = mod(hx + hy, 2.0), v = clamp(k * 1.7 - hx * 0.05, 0.0, 1.0), h = clamp(k * 1.7 - hy * 0.08, 0.0, 1.0); bool V = (mod(hx, 2.0) < 1.0 ? uv.y : 1.0 - uv.y) < v * 1.001, Hh = (mod(hy, 2.0) < 1.0 ? uv.x : 1.0 - uv.x) < h * 1.001; if (!V && !Hh) return none; bool useV = V && (!Hh || over < 1.0); vec2 f = useV ? vec2(fract(uv.x * 14.0), uv.y * 8.0 * 1.5) : vec2(fract(uv.y * 8.0), uv.x * 14.0 * 1.5); float id = useV ? hx : hy + 3.0; vec3 q[4] = vec3[](vec3(0.80, 0.18, 0.15), vec3(0.10, 0.10, 0.11), vec3(0.16, 0.52, 0.27), vec3(0.95, 0.72, 0.20)); vec3 c = q[int(mod(id, 3.0))]; float z = abs(fract(f.y) - 0.5) + abs(f.x - 0.5); if (z < 0.30) c = q[3]; if (z < 0.15) c = q[int(mod(id + 1.0, 3.0))]; if (min(f.x, 1.0 - f.x) < 0.07) c = q[3] * 0.9; c *= 0.78 + 0.30 * smoothstep(0.0, 0.25, min(f.x, 1.0 - f.x)); return vec4(c, 1.0);
}

vec4 effect(vec2 uv, vec2 p, float k, bool leaving) {
	if (kind == 0) return world_0(uv, p, k, leaving);
	if (kind == 1) return world_1(uv, p, k, leaving);
	if (kind == 2) return world_2(uv, p, k, leaving);
	if (kind == 3) return world_3(uv, p, k, leaving);
	if (kind == 4) return world_4(uv, p, k, leaving);
	if (kind == 5) return world_5(uv, p, k, leaving);
	if (kind == 6) return world_6(uv, p, k, leaving);
	if (kind == 7) return world_7(uv, p, k, leaving);
	if (kind == 8) return world_8(uv, p, k, leaving);
	if (kind == 9) return world_9(uv, p, k, leaving);
	if (kind == 10) return world_10(uv, p, k, leaving);
	if (kind == 11) return world_11(uv, p, k, leaving);
	if (kind == 12) return world_12(uv, p, k, leaving);
	if (kind == 13) return world_13(uv, p, k, leaving);
	if (kind == 14) return world_14(uv, p, k, leaving);
	if (kind == 15) return world_15(uv, p, k, leaving);
	if (kind == 16) return world_16(uv, p, k, leaving);
	if (kind == 17) return world_17(uv, p, k, leaving);
	if (kind == 18) return world_18(uv, p, k, leaving);
	if (kind == 19) return world_19(uv, p, k, leaving);
	if (kind == 20) return world_20(uv, p, k, leaving);
	if (kind == 21) return world_21(uv, p, k, leaving);
	if (kind == 22) return world_22(uv, p, k, leaving);
	if (kind == 23) return world_23(uv, p, k, leaving);
	if (kind == 24) return world_24(uv, p, k, leaving);
	if (kind == 25) return world_25(uv, p, k, leaving);
	if (kind == 26) return world_26(uv, p, k, leaving);
	if (kind == 27) return world_27(uv, p, k, leaving);
	return none;
}

void fragment() {
	float k = smoothstep(0.0, 1.0, clamp(min(t, 1.0 - t) / 0.42, 0.0, 1.0));
	vec2 p = (UV * 2.0 - 1.0) * vec2(aspect, 1.0);
	COLOR = k <= 0.0005 ? vec4(0.0) : effect(UV, p, k, t > 0.5);
}
