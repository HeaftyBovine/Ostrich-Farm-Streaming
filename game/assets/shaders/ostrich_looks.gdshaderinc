// Every look of the ostriches and of what they wear. The shaders are put together from this file by OstrichStyles.cs
// (and by ostrich.gdshader for the normal look), with these switches:
//   STYLE   0 normal  1 wire frame  2 cartoon  3 hologram  4 gold  5 balloon  6 paper  7 see-through body
//   WORN    a cosmetic: its colour comes from the vertices and UV.x is how strongly it shines by itself
//   FADED   see-through, for everyone outside the spotlight and for looks that are always see-through
//   OUTLINE the dark line around a cartoon
#ifndef STYLE
#define STYLE 0
#endif

// One mesh, one material, one draw state for every ostrich. Colours are per-instance values, so
// palettes (and later subscriber mappings) never touch the model.
// UV.x selects the colour region, UV.y lightens or darkens it.
#ifndef WORN
instance uniform vec3 feather_color : source_color = vec3(0.16, 0.15, 0.14);
instance uniform vec3 plume_color : source_color = vec3(0.93, 0.9, 0.85);
instance uniform vec3 neck_color : source_color = vec3(0.81, 0.65, 0.59);
instance uniform vec3 leg_color : source_color = vec3(0.76, 0.61, 0.55);
instance uniform vec3 beak_color : source_color = vec3(0.75, 0.56, 0.41);
instance uniform float feather_variation = 0.5;
instance uniform float highlight = 0.0;
instance uniform float hide_crest = 0.0; // 1 while a hat covers the head feathers
#endif

#ifdef FADED
uniform float fade = 0.6;
uniform bool depth_only = false; // first pass: hides what lies behind the front surface, so nobody looks like glass
#endif

varying vec3 tint;
varying float shine;
varying flat float dark; // 1 for the eyes
#if STYLE == 1 || STYLE == 6
varying vec3 edge; // distance to the three sides of a face, written by MeshForge.cs
#endif
#if STYLE == 3
varying vec3 place;
#endif

void vertex() {
	shine = 0.0; dark = 0.0;
#ifdef WORN
	tint = COLOR.rgb; shine = UV.x * 0.9;
#else
	int region = int(UV.x * 16.0);
	vec3 c = feather_color;
	if (region == 1) c = plume_color;
	else if (region == 2) c = neck_color;
	else if (region == 3) c = leg_color;
	else if (region == 4) c = beak_color;
	else if (region == 5) { c = vec3(0.012, 0.009, 0.008); dark = 1.0; }
	else if (region == 6) c = vec3(1.0);
	else if (region == 7 || region == 9) c = mix(neck_color, plume_color, 0.55);
	else if (region == 8) c = leg_color * 0.35;
	else if (region == 10) c = mix(vec3(0.80, 0.74, 0.58), plume_color, 0.22);
	else if (region == 11) { c = feather_color / max(max(feather_color.r, max(feather_color.g, feather_color.b)), 0.02); c = mix(c, vec3(1.0), 0.15); shine = 1.0; }
	if (region == 9 && hide_crest > 0.5) VERTEX = vec3(0.0, 2.7, 0.7); // folded into the head
	float contrast = region <= 1 ? 1.0 + feather_variation * 1.4 : 1.2;
	tint = c * clamp(1.0 + (UV.y - 0.5) * 2.0 * contrast, 0.2, 1.9);
#endif
#if STYLE == 1 || STYLE == 6
	edge = CUSTOM0.xyz;
#endif
#if STYLE == 3
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	// Now and then a slice slips sideways.
	float slice = floor(place.y * 7.0), tick = floor(TIME * 9.0), slip = step(0.965, fract(sin(slice * 12.9898 + tick * 78.233) * 43758.5453));
	VERTEX.x += slip * 0.09;
#endif
#ifdef OUTLINE
#ifdef WORN
	VERTEX += NORMAL * 0.009;
#else
	VERTEX += NORMAL * (region == 5 || region == 6 || region == 9 ? 0.004 : 0.012);
#endif
#endif
}

vec3 bright(vec3 c, float least) { float m = max(max(c.r, max(c.g, c.b)), 0.01); return c * max(1.0, least / m); }

void fragment() {
	vec3 c = tint, own = tint * shine;
	float alpha = 1.0, facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	ROUGHNESS = 1.0;
#if defined(OUTLINE)
	c = vec3(0.0); own = tint * 0.05;
#elif STYLE == 1
	vec3 w = fwidth(edge), e = smoothstep(w * 0.75, w * 2.0, edge); float line = 1.0 - min(e.x, min(e.y, e.z));
	if (dark < 0.5 && line < 0.5) discard;
	own = dark > 0.5 ? vec3(0.9) : bright(tint, 0.55) * (1.05 + shine); c = vec3(0.0);
#elif STYLE == 3
	vec3 h = mix(bright(tint, 0.55), vec3(0.20, 0.85, 1.0), 0.60); float rim = pow(1.0 - facing, 2.0), scan = 0.62 + 0.38 * smoothstep(0.25, 0.75, 0.5 + 0.5 * sin(place.y * 95.0 - TIME * 5.0)), sweep = smoothstep(0.93, 1.0, sin(place.y * 1.9 - TIME * 1.7));
	own = h * (0.55 + rim * 1.5 + sweep * 0.6 + shine) * scan * (0.96 + 0.04 * sin(TIME * 47.0)); c = vec3(0.0); alpha = clamp(0.60 + rim * 0.45 + sweep * 0.2, 0.0, 1.0) * (0.72 + 0.28 * scan);
#elif STYLE == 4
	// A small imaginary studio reflected in polished metal, so it also shines without a sky.
	vec3 r = reflect(-VIEW, NORMAL); float up = r.y * 0.5 + 0.5, band = smoothstep(0.40, 0.50, up) * smoothstep(0.80, 0.62, up), lamp = pow(clamp(dot(r, normalize(vec3(-0.45, 0.65, 0.62))), 0.0, 1.0), 22.0);
	float l = dot(tint, vec3(0.3, 0.6, 0.1)); vec3 deep = vec3(0.13, 0.045, 0.004), gold = vec3(0.80, 0.37, 0.030), pale = vec3(1.0, 0.70, 0.20); float v = clamp(0.08 + 0.52 * up * up + band * 0.42 + (l - 0.35) * 0.30, 0.0, 1.0);
	c = v < 0.5 ? mix(deep, gold, v * 2.0) : mix(gold, pale, v * 2.0 - 1.0); c = mix(c, vec3(0.03, 0.015, 0.0), dark); own = c * 0.34 + vec3(1.0, 0.92, 0.72) * lamp * 0.85; c *= 0.70;
#elif STYLE == 5
	vec3 r = reflect(-VIEW, NORMAL); c = bright(mix(vec3(dot(tint, vec3(0.3, 0.6, 0.1))), tint, 1.35), dark > 0.5 ? 0.0 : 0.045); c = max(c, 0.0);
	float lamp = smoothstep(0.90, 0.96, dot(r, normalize(vec3(-0.42, 0.70, 0.60)))), low = smoothstep(0.955, 0.985, dot(r, normalize(vec3(0.55, -0.35, 0.75)))), thin = pow(1.0 - facing, 2.2);
	own += c * (0.10 + thin * 0.42) + vec3(1.0) * (lamp * 0.62 + low * 0.16 + thin * 0.05);
#elif STYLE == 6
	vec3 w = fwidth(edge), e = smoothstep(vec3(0.0), w * 1.3 + 0.004, edge); float fold = 1.0 - min(e.x, min(e.y, e.z));
	c = mix(bright(tint, dark > 0.5 ? 0.0 : 0.06), vec3(1.0), 0.03); c = mix(c, vec3(1.0), fold * 0.09 * (1.0 - dark)); own += c * 0.05;
#elif STYLE == 7
	vec3 h = mix(bright(tint, 0.5), vec3(0.35, 0.75, 1.0), 0.35); float rim = pow(1.0 - facing, 1.7); c = h * 0.12; own = h * (0.10 + rim * 1.35); alpha = 0.16 + rim * 0.74;
#elif !defined(WORN)
	// Soft rim keeps dark birds readable against the grass, also at small sizes.
	own += tint * pow(1.0 - facing, 3.0) * 0.25;
#endif
	ALBEDO = c;
#ifndef WORN
	own += vec3(1.0, 0.75, 0.25) * highlight * (0.10 + pow(1.0 - facing, 3.0) * 0.9);
#endif
	EMISSION = own;
#ifdef FADED
	ALPHA = depth_only ? 0.0 : alpha * (1.0 - fade);
#endif
}

#if STYLE == 2 && !defined(OUTLINE)
void light() {
	// Three flat tones instead of a soft gradient.
	float l = dot(NORMAL, LIGHT) * 0.5 + 0.5, tone = 0.30 + 0.40 * smoothstep(0.42, 0.45, l) + 0.42 * smoothstep(0.70, 0.73, l);
	DIFFUSE_LIGHT += tone * mix(0.45, 1.0, smoothstep(0.35, 0.55, ATTENUATION)) * LIGHT_COLOR / PI;
}
#endif
