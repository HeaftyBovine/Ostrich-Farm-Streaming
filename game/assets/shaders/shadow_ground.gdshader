shader_type spatial;
render_mode blend_mix, depth_draw_never, specular_disabled, ambient_light_disabled, fog_disabled;
// Ground that is empty except where a shadow falls on it. For a transparent picture.
void fragment() { ALBEDO = vec3(0.0); ALPHA = 1.0; }
void light() { if (LIGHT_IS_DIRECTIONAL) ALPHA = min(ALPHA, (1.0 - ATTENUATION) * 0.42); }
