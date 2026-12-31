shader_type spatial;
render_mode blend_mix, cull_disabled, unshaded, depth_draw_never, shadows_disabled;
uniform int shape = 0; // 0 soft dot, 1 petal, 2 square, 3 streak, 4 leaf
uniform float glow = 0.0;
uniform float opacity = 1.0;
void vertex() {
	vec3 o = MODEL_MATRIX[3].xyz;
	float s = length(MODEL_MATRIX[0].xyz);
	if (shape == 3) { // streaks fall straight and only turn towards the camera
		vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), CAMERA_POSITION_WORLD - o));
		MODELVIEW_MATRIX = VIEW_MATRIX * mat4(vec4(side * s * 0.014, 0.0), vec4(vec3(0.03, 1.0, 0.0) * s, 0.0), vec4(0.0, 0.0, 1.0, 0.0), vec4(o, 1.0));
	} else {
		float a = INSTANCE_CUSTOM.x + TIME * (shape == 0 ? 0.0 : 1.5 + fract(o.x) * 2.0) + o.y * (shape == 0 ? 0.0 : 1.2);
		float flip = shape == 0 ? 1.0 : 0.35 + 0.65 * abs(cos(a * 1.7));
		vec2 q = mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a))) * (VERTEX.xy * vec2(1.0, flip));
		VERTEX = vec3(q, 0.0);
		MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * s, INV_VIEW_MATRIX[1] * s, INV_VIEW_MATRIX[2] * s, vec4(o, 1.0));
	}
}
void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float a = 1.0;
	if (shape == 0) a = smoothstep(1.0, 0.25, length(p));
	else if (shape == 1) a = smoothstep(1.0, 0.85, length(p * vec2(1.7, 1.0) + vec2(0.0, 0.25 * p.x * p.x)));
	else if (shape == 3) a = smoothstep(1.0, 0.0, abs(p.y)) * 0.55;
	else if (shape == 4) a = smoothstep(0.05, 0.0, abs(p.x) - 0.62 * (1.0 - p.y * p.y) * (0.75 + 0.25 * cos(p.y * 18.0)));
	ALBEDO = pow(COLOR.rgb, vec3(2.2)) * (1.0 + glow);
	ALPHA = a * COLOR.a * opacity * smoothstep(1.0, 5.0, -VERTEX.z); // nothing big and blurry right in front of the camera
}
