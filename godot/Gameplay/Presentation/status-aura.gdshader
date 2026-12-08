shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, depth_draw_never;
uniform vec3 status_weights = vec3(0.0);
void vertex() { VERTEX += NORMAL * 0.035; }
void fragment() {
 float fire = pow(max(0.0, sin(UV.x * 63.0 + sin(UV.y * 18.0 - TIME * 5.0) * 2.0)), 5.0) * status_weights.y;
 float poison = pow(max(0.0, sin(UV.x * 40.0 + UV.y * 28.0 - TIME * 2.0)), 12.0) * status_weights.x;
 float blood = pow(max(0.0, sin(UV.x * 55.0 + TIME * 0.8)), 18.0) * (1.0 - UV.y) * status_weights.z;
 vec3 tint = vec3(0.25, 0.95, 0.18) * poison + vec3(1.0, 0.25, 0.025) * fire + vec3(0.65, 0.015, 0.025) * blood;
 ALBEDO = tint;
 EMISSION = tint * (1.0 + fire * 2.0);
 ALPHA = clamp(poison * 0.55 + fire * 0.75 + blood * 0.85, 0.0, 0.85);
}
