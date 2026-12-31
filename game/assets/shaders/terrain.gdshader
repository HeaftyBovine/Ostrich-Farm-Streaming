shader_type spatial;
render_mode diffuse_lambert_wrap, specular_disabled;

uniform sampler2D dirt_mask : filter_linear, repeat_disable;
uniform sampler2D noise : filter_linear_mipmap, repeat_enable;
uniform vec4 mask_area; // min x, min z, size x, size z
uniform vec3 grass_a : source_color = vec3(0.42, 0.55, 0.25);
uniform vec3 grass_b : source_color = vec3(0.60, 0.66, 0.33);
uniform vec3 dirt_a : source_color = vec3(0.70, 0.55, 0.38);
uniform vec3 dirt_b : source_color = vec3(0.80, 0.67, 0.49);

varying vec3 wpos;

void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	float broad = texture(noise, wpos.xz * 0.021).r;
	float fine = texture(noise, wpos.xz * 0.19).r;
	vec3 grass = mix(grass_a, grass_b, smoothstep(0.3, 0.7, broad * 0.75 + fine * 0.25));
	vec2 uv = (wpos.xz - mask_area.xy) / mask_area.zw;
	float dirt = 0.0;
	if (uv.x > 0.0 && uv.x < 1.0 && uv.y > 0.0 && uv.y < 1.0) dirt = texture(dirt_mask, uv).r;
	dirt = smoothstep(0.38, 0.55, dirt + (fine - 0.5) * 0.35);
	ALBEDO = mix(grass, mix(dirt_a, dirt_b, fine), dirt) * (0.94 + 0.12 * fine);
	ROUGHNESS = 1.0;
}
