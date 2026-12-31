shader_type canvas_item;
render_mode blend_disabled, unshaded;
// Prepares a picture for the trip to a browser as an ordinary photo: the colours on top and, for a see-through picture, how solid each point is below.
uniform sampler2D picture : repeat_disable, filter_linear;
uniform vec4 rows = vec4(1080.0, 0.0, 1080.0, 0.0); // height, start of the lower half or 0, height of everything
void fragment() {
	float y = UV.y * rows.z;
	if (rows.y > 0.0 && y >= rows.y) COLOR = vec4(vec3(textureLod(picture, vec2(UV.x, min((y - rows.y) / rows.x, 1.0)), 0.0).a), 1.0);
	else COLOR = vec4(textureLod(picture, vec2(UV.x, min(y / rows.x, 1.0)), 0.0).rgb, 1.0);
}
