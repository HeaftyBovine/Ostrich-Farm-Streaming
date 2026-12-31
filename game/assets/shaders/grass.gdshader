shader_type spatial;
render_mode cull_disabled, diffuse_lambert_wrap, specular_disabled, shadows_disabled;

uniform vec3 base_color : source_color = vec3(0.40, 0.52, 0.23);
uniform vec3 tip_color : source_color = vec3(0.70, 0.75, 0.38);
uniform float wind = 0.10;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	float sway = sin(TIME * 1.6 + origin.x * 0.35 + origin.z * 0.22) + 0.4 * sin(TIME * 3.7 + origin.x * 1.3);
	VERTEX.x += sway * wind * UV.y * UV.y;
	// Lit like the ground beneath it, which avoids noisy shading on thin blades.
	NORMAL = vec3(0.0, 1.0, 0.0);
	COLOR.rgb = mix(base_color, tip_color, UV.y) * (0.88 + 0.24 * INSTANCE_CUSTOM.x);
}

void fragment() {
	ALBEDO = COLOR.rgb;
	ROUGHNESS = 1.0;
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
}
