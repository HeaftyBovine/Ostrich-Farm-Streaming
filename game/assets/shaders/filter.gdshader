shader_type canvas_item;
// blend_disabled replaces the picture including its transparency, so filters also work in a transparent output.
render_mode blend_disabled, unshaded;
// Everything that happens to the finished picture: one filter, then the adjustments. PictureFilter.cs lists the filters.
uniform sampler2D screen : repeat_disable, filter_linear;
uniform bool plain = true;        // nothing to do
uniform bool see_through = false;
uniform int kind = 0;
uniform float strength = 1.0;
uniform vec4 grade = vec4(1.0, 1.0, 1.0, 0.0); // brightness, contrast, saturation, warmth
uniform vec4 extra = vec4(0.0);                // vignette, grain, sharpen, colour fringe
uniform float px = 1.0;                        // size of one step, so that every resolution looks the same

const vec3 LUMA = vec3(0.299, 0.587, 0.114);
float hash(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f); return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
vec3 to_light(vec3 c) { return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }
vec3 to_screen(vec3 c) { return mix(c * 12.92, 1.055 * pow(max(c, 0.0001), vec3(1.0 / 2.4)) - 0.055, step(0.0031308, c)); }
// In a transparent picture the light was multiplied by its transparency before it became a screen colour, which makes
// everything half transparent too bright. This gives back the true colour. Filters work on it, and the end multiplies again.
vec4 look(vec2 uv) { vec4 c = textureLod(screen, uv, 0.0); if (see_through && c.a > 0.003 && c.a < 0.997) c.rgb = to_screen(min(to_light(c.rgb) / c.a, vec3(1.0))); return clamp(c, 0.0, 1.0); }
float grey(vec2 uv) { vec4 c = textureLod(screen, uv, 0.0); return dot(c.rgb, LUMA) - (1.0 - c.a) * 0.3; } // empty counts as darker than black, so outlines are found all around

float edges(vec2 uv, vec2 d) {
	float a = grey(uv + vec2(-d.x, -d.y)), b = grey(uv + vec2(0.0, -d.y)), c = grey(uv + vec2(d.x, -d.y)), e = grey(uv + vec2(-d.x, 0.0)), f = grey(uv + vec2(d.x, 0.0)), g = grey(uv + vec2(-d.x, d.y)), h = grey(uv + vec2(0.0, d.y)), i = grey(uv + d);
	return length(vec2(a + 2.0 * e + g - c - 2.0 * f - i, a + 2.0 * b + c - g - 2.0 * h - i));
}
vec4 soft(vec2 uv, vec2 d) { vec4 s = vec4(0.0); for (int k = 0; k < 12; k++) { float a = float(k) * 2.39996, r = sqrt((float(k) + 0.5) / 12.0); s += textureLod(screen, uv + vec2(cos(a), sin(a)) * r * d, 0.0); } s /= 12.0; if (s.a > 0.003) s.rgb /= s.a; return s; }
vec2 blocks(vec2 uv, vec2 p, float size) { vec2 b = p * max(1.0, floor(size)); return (floor(uv / b) + 0.5) * b; }

vec4 film(vec2 uv) { vec4 c = look(uv); vec3 x = c.rgb; x = mix(x, x * x * (3.0 - 2.0 * x), 0.5); x = x * vec3(1.05, 0.98, 0.84) + vec3(0.045, 0.025, 0.03); float g = dot(x, LUMA); return vec4(mix(vec3(g), x, 0.88), c.a); }
vec4 cinema(vec2 uv) { vec4 c = look(uv); float g = dot(c.rgb, LUMA); vec3 x = mix(c.rgb, c.rgb * c.rgb * (3.0 - 2.0 * c.rgb), 0.6); x += mix(vec3(-0.05, 0.02, 0.09), vec3(0.09, 0.02, -0.08), smoothstep(0.15, 0.8, g)); return vec4(x, c.a); }
vec4 mono(vec2 uv) { vec4 c = look(uv); float g = dot(c.rgb, vec3(0.35, 0.5, 0.15)); g = mix(g, g * g * (3.0 - 2.0 * g), 0.7); return vec4(vec3(g), c.a); }
vec4 sepia(vec2 uv) { vec4 c = look(uv); float g = dot(c.rgb, LUMA); g = mix(g, smoothstep(0.02, 0.98, g), 0.5); return vec4(mix(vec3(0.13, 0.07, 0.03), vec3(1.0, 0.90, 0.70), g), c.a); }
vec4 candy(vec2 uv) { vec4 c = look(uv); float g = smoothstep(0.05, 0.9, dot(c.rgb, LUMA)); vec3 d = g < 0.5 ? mix(vec3(0.24, 0.10, 0.45), vec3(0.98, 0.42, 0.66), g * 2.0) : mix(vec3(0.98, 0.42, 0.66), vec3(1.0, 0.95, 0.78), g * 2.0 - 1.0); return vec4(mix(d, c.rgb, 0.25), c.a); }
vec4 dream(vec2 uv, vec2 p) { vec4 c = look(uv), s = soft(uv, p * 16.0); vec3 b = 1.0 - (1.0 - c.rgb) * (1.0 - s.rgb * 0.62); b = mix(b, vec3(1.0, 0.93, 0.97), 0.10); return vec4(b * vec3(1.0, 0.965, 1.0), c.a); }
vec4 comic(vec2 uv, vec2 p) {
	vec4 c = soft(uv, p * 1.6); float a = look(uv).a, g = max(0.001, dot(c.rgb, LUMA)), q = (floor(g * 5.0) + 0.5 + smoothstep(0.35, 0.65, fract(g * 5.0)) - 0.5) / 5.0;
	vec3 x = c.rgb * (q / g); x = mix(vec3(dot(x, LUMA)), x, 1.45); return vec4(mix(x, vec3(0.05, 0.04, 0.07), smoothstep(0.28, 0.62, edges(uv, p * 1.25))), a);
}
vec4 oil(vec2 uv, vec2 p) {
	// The calmest of four neighbouring patches wins, which leaves flat strokes with clear borders.
	vec4 best = vec4(0.0); float least = 99.0;
	for (int s = 0; s < 4; s++) {
		vec2 dir = vec2(s % 2 == 0 ? -1.0 : 1.0, s < 2 ? -1.0 : 1.0); vec4 sum = vec4(0.0); vec3 sq = vec3(0.0);
		for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) { vec4 c = textureLod(screen, uv + dir * vec2(float(x), float(y)) * p * 1.5, 0.0); sum += c; sq += c.rgb * c.rgb; }
		sum /= 16.0; float v = dot(abs(sq / 16.0 - sum.rgb * sum.rgb), vec3(1.0)); if (v < least) { least = v; best = sum; }
	}
	if (best.a > 0.003) best.rgb /= best.a; float g = dot(best.rgb, LUMA); return vec4(mix(vec3(g), best.rgb, 1.25), best.a);
}
vec4 pixels(vec2 uv, vec2 p) { vec4 c = look(blocks(uv, p, 2.0 + 5.0 * strength)); c.rgb = floor(c.rgb * 11.0 + 0.5) / 11.0; c.a = step(0.5, c.a); return c; }
vec4 handheld(vec2 uv, vec2 p) {
	float size = 2.0 + 4.0 * strength; vec2 b = blocks(uv, p, size); vec4 c = look(b); vec2 cell = floor(uv / (p * max(1.0, floor(size)))); float d = mod(cell.x + cell.y, 2.0) * 0.5 - 0.25;
	float g = floor(clamp(smoothstep(0.05, 0.85, dot(c.rgb, LUMA)) * 3.0 + 0.5 + d, 0.0, 3.0)); vec3 x = g < 0.5 ? vec3(0.10, 0.16, 0.20) : g < 1.5 ? vec3(0.24, 0.38, 0.36) : g < 2.5 ? vec3(0.52, 0.66, 0.42) : vec3(0.86, 0.90, 0.62); return vec4(x, step(0.5, c.a));
}
vec4 tube(vec2 uv, vec2 p) {
	vec2 q = uv - 0.5; q *= 1.0 + 0.10 * strength * dot(q, q); vec2 w = q + 0.5; float f = 1.3 * p.x; vec4 c = look(w); c.r = look(w + vec2(f, 0.0)).r; c.b = look(w - vec2(f, 0.0)).b;
	float line = 0.80 + 0.20 * sin(uv.y / p.y * 2.0944); int k = int(mod(floor(uv.x / p.x), 3.0)); vec3 mask = k == 0 ? vec3(1.12, 0.94, 0.94) : k == 1 ? vec3(0.94, 1.12, 0.94) : vec3(0.94, 0.94, 1.12);
	c.rgb = c.rgb * line * mask * 1.18; vec2 o = step(vec2(0.0), w) * step(w, vec2(1.0)); c.rgb *= o.x * o.y * (1.0 - 0.35 * smoothstep(0.35, 0.75, length(q))); if (see_through) c.a *= o.x * o.y; return c;
}
vec4 tape(vec2 uv, vec2 p) {
	float y = floor(uv.y / p.y / 2.0), t = floor(TIME * 14.0), band = smoothstep(0.03, 0.0, abs(fract(uv.y - TIME * 0.09) - 0.5)); float j = (hash(vec2(y, t)) - 0.5) * (0.8 + 9.0 * band) * p.x;
	vec2 w = uv + vec2(j, 0.0); vec4 c = look(w); vec3 bleed = vec3(0.0); for (int k = 1; k <= 5; k++) bleed += look(w - vec2(float(k) * 1.8 * p.x, 0.0)).rgb; bleed /= 5.0;
	float g = dot(c.rgb, LUMA); vec3 x = g + (bleed - dot(bleed, LUMA)) * 1.15; x += band * 0.12 + (hash(vec2(uv.x / p.x, y + t * 7.0)) - 0.5) * (0.07 + 0.3 * band); return vec4(x * vec3(0.98, 1.0, 1.05) * 0.93 + 0.045, c.a);
}
vec4 night(vec2 uv, vec2 p) { vec4 c = look(uv); float g = pow(dot(c.rgb, LUMA), 0.72) * 1.1 + dot(soft(uv, p * 9.0).rgb, LUMA) * 0.18; g += (hash(floor(uv / p / 1.5) + fract(TIME) * 91.0) - 0.5) * 0.16; g *= 0.94 + 0.06 * sin(uv.y / p.y * 1.6); return vec4(vec3(0.16, 1.0, 0.30) * g + vec3(0.75) * smoothstep(0.85, 1.2, g), c.a); }
vec4 thermal(vec2 uv, vec2 p) {
	float g = smoothstep(0.02, 0.92, dot(soft(uv, p * 2.5).rgb, LUMA)); vec3 x = g < 0.25 ? mix(vec3(0.03, 0.0, 0.20), vec3(0.35, 0.0, 0.60), g * 4.0) : g < 0.5 ? mix(vec3(0.35, 0.0, 0.60), vec3(0.90, 0.10, 0.32), g * 4.0 - 1.0) : g < 0.75 ? mix(vec3(0.90, 0.10, 0.32), vec3(1.0, 0.62, 0.05), g * 4.0 - 2.0) : mix(vec3(1.0, 0.62, 0.05), vec3(1.0, 1.0, 0.82), g * 4.0 - 3.0);
	return vec4(x, look(uv).a);
}
vec4 dots(vec2 uv, vec2 p) {
	float size = 7.0; mat2 r = mat2(vec2(0.819, 0.574), vec2(-0.574, 0.819)); vec2 q = r * (uv / p) / size, cell = floor(q) + 0.5; vec4 c = look((transpose(r) * (cell * size)) * p); vec4 own = look(uv);
	float g = 1.0 - dot(c.rgb, LUMA), d = length(q - cell), ink = smoothstep(0.09, -0.09, d - 0.66 * sqrt(g)); vec3 paper = vec3(0.98, 0.95, 0.88); vec3 tone = mix(vec3(dot(own.rgb, LUMA)), own.rgb, 1.8) * 0.78; return vec4(mix(mix(paper, own.rgb, 0.24), tone, ink * 0.88), own.a);
}
vec4 sketch(vec2 uv, vec2 p) {
	vec4 c = look(uv); float g = dot(soft(uv, p * 2.0).rgb, LUMA), e = smoothstep(0.10, 0.55, edges(uv, p * 1.2)); vec2 h = uv / p; float n = noise(h * 0.35) * 1.4;
	float a = smoothstep(0.35, 0.65, 0.5 + 0.5 * sin((h.x + h.y) * 0.75 + n)), b = smoothstep(0.35, 0.65, 0.5 + 0.5 * sin((h.x - h.y) * 0.75 + n)); float shade = (1.0 - a) * smoothstep(0.52, 0.28, g) * 0.45 + (1.0 - b) * smoothstep(0.32, 0.12, g) * 0.45;
	float ink = clamp(e * (0.75 + 0.35 * noise(h * 0.6)) + shade, 0.0, 1.0); return vec4(mix(vec3(0.97, 0.955, 0.92) - 0.04 * noise(h * 0.8), vec3(0.17, 0.17, 0.20), ink), c.a);
}
vec4 blueprint(vec2 uv, vec2 p) { vec4 c = look(uv); vec2 h = uv / p; float e = smoothstep(0.10, 0.50, edges(uv, p)); vec2 g = abs(fract(h / 40.0) - 0.5) * 40.0; float grid = max(smoothstep(19.0, 20.0, g.x), smoothstep(19.0, 20.0, g.y)) * 0.13; vec3 x = mix(vec3(0.05, 0.20, 0.46), vec3(0.10, 0.31, 0.62), dot(c.rgb, LUMA)); return vec4(mix(x + grid, vec3(0.90, 0.96, 1.0), e), c.a); }
vec4 neon(vec2 uv, vec2 p) { vec4 c = look(uv); float e = smoothstep(0.12, 0.6, edges(uv, p)), w = 0.0; for (int k = 0; k < 6; k++) { float a = float(k) * 1.0472; w += edges(uv + vec2(cos(a), sin(a)) * p * 4.0, p * 2.0); } vec3 hue = 0.55 + 0.45 * cos(6.2832 * (dot(c.rgb, vec3(0.6, 0.9, 0.3)) * 0.8 + uv.x * 0.35 + vec3(0.02, 0.35, 0.62))); return vec4(c.rgb * 0.10 + vec3(0.02, 0.01, 0.05) + hue * (e * 1.15 + min(w / 6.0, 1.0) * 0.45), c.a); }

vec4 filtered(vec2 uv, vec2 p) {
	if (kind == 1) return film(uv);
	if (kind == 2) return cinema(uv);
	if (kind == 3) return mono(uv);
	if (kind == 4) return sepia(uv);
	if (kind == 5) return candy(uv);
	if (kind == 6) return dream(uv, p);
	if (kind == 7) return comic(uv, p);
	if (kind == 8) return oil(uv, p);
	if (kind == 9) return pixels(uv, p);
	if (kind == 10) return handheld(uv, p);
	if (kind == 11) return tube(uv, p);
	if (kind == 12) return tape(uv, p);
	if (kind == 13) return night(uv, p);
	if (kind == 14) return thermal(uv, p);
	if (kind == 15) return dots(uv, p);
	if (kind == 16) return sketch(uv, p);
	if (kind == 17) return blueprint(uv, p);
	if (kind == 18) return neon(uv, p);
	return look(uv);
}

void fragment() {
	vec2 uv = UV, p = px / vec2(textureSize(screen, 0)), q = uv - 0.5;
	vec4 c = look(uv);
	if (kind > 0) {
		vec4 f = filtered(uv, p); bool solid = kind == 9 || kind == 10 || kind == 11; // these move the picture itself, so a mix would show it twice
		c = strength <= 0.0 ? c : solid ? f : mix(c, f, strength);
	}
	if (extra.w > 0.0) { vec2 d = q * extra.w * 0.022 * (0.4 + 2.0 * dot(q, q)); if (kind == 0) { c.r = look(uv + d).r; c.b = look(uv - d).b; } else { c.r += (look(uv + d).r - look(uv).r) * 0.8; c.b += (look(uv - d).b - look(uv).b) * 0.8; } }
	if (extra.z > 0.0) { vec3 n = (look(uv + vec2(p.x, 0.0)).rgb + look(uv - vec2(p.x, 0.0)).rgb + look(uv + vec2(0.0, p.y)).rgb + look(uv - vec2(0.0, p.y)).rgb) * 0.25; c.rgb += (look(uv).rgb - n) * extra.z * 1.6; }
	vec3 x = c.rgb;
	x *= mix(vec3(1.0), grade.w > 0.0 ? vec3(1.14, 1.02, 0.80) : vec3(0.84, 0.98, 1.18), abs(grade.w));
	x *= grade.x; x = (x - 0.5) * grade.y + 0.5; x = mix(vec3(dot(x, LUMA)), x, grade.z);
	x *= 1.0 - extra.x * 0.85 * smoothstep(0.28, 0.78, length(q * vec2(1.0, 0.92)));
	if (extra.y > 0.0) x += (hash(floor(uv / p) + fract(TIME * 1.7) * 173.0) - 0.5) * extra.y * 0.24;
	if (plain) x = c.rgb;
	COLOR = vec4(clamp(x, 0.0, 1.0) * c.a, c.a);
}
