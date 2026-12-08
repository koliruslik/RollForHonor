shader_type fog;
uniform float strength = 0.05;
void fog() {
 vec3 p = WORLD_POSITION;
 float drift = sin(p.x * 0.28 + TIME * 0.12) * sin(p.z * 0.23 - TIME * 0.16);
 float bank = smoothstep(0.05, 0.85, drift * 0.5 + 0.5);
 DENSITY = strength * bank * exp(-max(p.y, 0.0) * 1.3);
 ALBEDO = vec3(0.38, 0.44, 0.48);
}
