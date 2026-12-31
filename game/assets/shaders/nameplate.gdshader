shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never, fog_disabled;
// Draws a nameplate of any width from a 640x192 picture: 224 px caps, and a middle that repeats.

uniform sampler2DArray plates : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
instance uniform float layer = 0.0;
instance uniform float opacity = 1.0;
instance uniform vec3 shape = vec3(2.0, 0.4, 0.0); // width, height, shift in metres

void vertex() {
	// Always faces the camera, like the text in front of it.
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
	VERTEX.xy = VERTEX.xy * shape.xy + vec2(shape.z, 0.0);
}

void fragment() {
	float px = shape.y / 192.0;
	float width = shape.x / px, x = UV.x * width, middle = max(width - 448.0, 1.0), u;
	if (x < 224.0) u = x;
	else if (x > width - 224.0) u = 640.0 - (width - x);
	else {
		// Whole repeats only, so the pattern meets both caps.
		float n = max(1.0, round(middle / 192.0));
		u = 224.0 + fract((x - 224.0) / middle * n) * 192.0;
	}
	// Gradients of the unbroken coordinate avoid a seam in the mipmaps at each repeat.
	vec4 c = textureGrad(plates, vec3(u / 640.0, UV.y, layer), vec2(dFdx(x) / 640.0, dFdx(UV.y)), vec2(dFdy(x) / 640.0, dFdy(UV.y)));
	ALBEDO = c.rgb;
	ALPHA = c.a * opacity;
}
