shader_type spatial;
render_mode blend_add, unshaded, depth_draw_never, cull_disabled, shadows_disabled;
uniform float strength = 0.0;
void fragment() {
	float rings = 0.75 + 0.25 * sin((UV.y * 9.0 + TIME * 3.0) * 6.2832), side = pow(abs(dot(normalize(NORMAL), normalize(VIEW))), 1.5);
	ALBEDO = vec3(0.35, 1.0, 0.62) * rings; ALPHA = strength * (0.10 + 0.34 * side) * smoothstep(0.0, 0.12, UV.y) * smoothstep(1.0, 0.85, UV.y);
}
