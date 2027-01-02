shader_type canvas_item;
render_mode blend_premul_alpha;
// Evening light for the pictures of the Welcome page and for the ostriches between them alike.
uniform bool live = false; // pictures of a viewport arrive already multiplied with their transparency
uniform float shown = 1.0;
void fragment() {
	vec4 t = texture(TEXTURE, UV);
	vec3 c = live ? t.rgb / max(t.a, 0.004) : t.rgb;
	c = mix(vec3(dot(c, vec3(0.30, 0.59, 0.11))), c, 1.26);
	c = clamp((c - 0.46) * 1.16 + 0.50, 0.0, 1.0) * vec3(1.03, 1.0, 0.965);
	COLOR = vec4(min(c, 1.0) * t.a, t.a) * shown;
}
