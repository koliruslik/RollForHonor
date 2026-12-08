shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;
void vertex() { VERTEX += NORMAL * 0.055; }
void fragment() {
 float pulse = 0.65 + 0.35 * sin(TIME * 5.0);
 float bands = pow(max(0.0, sin(UV.y * 42.0 - TIME * 2.0)), 22.0);
 float sigil = pow(max(0.0, cos(UV.x * 25.1327)), 36.0) * smoothstep(0.2, 0.4, UV.y) * (1.0 - smoothstep(0.65, 0.85, UV.y));
 vec3 color = vec3(1.0, 0.38, 0.12);
 ALBEDO = color;
 EMISSION = color * pulse * 2.0;
 ALPHA = clamp((bands * 0.4 + sigil) * pulse, 0.0, 0.9);
}
