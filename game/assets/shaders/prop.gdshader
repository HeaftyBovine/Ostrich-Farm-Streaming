shader_type spatial;
render_mode cull_back, diffuse_lambert_wrap, specular_disabled;
// All props and cosmetics. Colour comes from the vertices; UV.x is how strongly a surface shines by itself.
instance uniform vec3 tint : source_color = vec3(1.0);
void fragment() {
	ALBEDO = COLOR.rgb * tint;
	ROUGHNESS = 1.0;
	EMISSION = COLOR.rgb * UV.x * 0.9;
}
