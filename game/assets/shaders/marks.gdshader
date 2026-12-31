shader_type spatial;
render_mode blend_mix, unshaded, depth_draw_never, shadows_disabled, cull_disabled;
// Tracks on the ground. INSTANCE_CUSTOM: tread, strength, distance along the track, width in metres. COLOR: colour of the mark.
varying flat vec4 info;
varying vec3 tone;
void vertex() { info = INSTANCE_CUSTOM; tone = COLOR.rgb; }
void fragment() {
	float x = UV.x * 2.0 - 1.0, d = info.z + UV.y * 0.26, a = 1.0; int t = int(info.x + 0.5);
	float edge = smoothstep(1.0, 0.86, abs(x));
	if (t == 0) { float v = fract((d + abs(x) * info.w * 0.55) / 0.24); a = 0.22 + 0.78 * smoothstep(0.42, 0.5, v) * step(0.08, abs(x)); } // tractor bars in a V
	else if (t == 1) { vec2 g = vec2(x * 2.5 + 0.5, d / 0.11); g.x += 0.5 * mod(floor(g.y), 2.0); vec2 f = fract(g); a = 0.2 + 0.8 * step(0.16, f.x) * step(0.22, f.y); } // blocks
	else if (t == 2) { a = 0.85; } // iron rim
	else if (t == 3) { a = 0.25 + 0.75 * step(0.45, fract(d / 0.17)); } // tank track
	else if (t == 4) { a = 0.55 + 0.3 * sin(d * 9.0); edge = smoothstep(1.0, 0.1, abs(x)); } // glow
	else { a = 0.7 + 0.25 * sin(x * 21.0 + sin(d * 3.0)); } // dragged hull
	ALBEDO = pow(tone, vec3(2.2)) * (t == 4 ? 1.5 : 1.0);
	ALPHA = a * edge * info.y;
}
