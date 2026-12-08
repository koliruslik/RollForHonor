shader_type canvas_item;
uniform int map_theme = 0;
uniform bool darkness = false;
uniform vec3 accent : source_color = vec3(0.5, 0.47, 0.4);
float tower(vec2 uv, float x, float w, float top) {
 return step(abs(uv.x - x), w) * smoothstep(top - 0.003, top, uv.y);
}
void fragment() {
 vec2 uv = UV;
 vec3 sky = mix(vec3(0.012, 0.02, 0.035), vec3(0.075, 0.09, 0.105), uv.y);
 float haze = sin(uv.x * 14.0 + TIME * 0.045) * sin(uv.y * 11.0 - TIME * 0.025) * 0.5 + 0.5;
 sky += vec3(0.045, 0.055, 0.065) * haze * smoothstep(0.15, 0.9, uv.y);
 float moon = exp(-length((uv - vec2(0.74, 0.25)) * vec2(1.0, 0.56)) * 12.0);
 sky += vec3(0.085, 0.11, 0.15) * moon;
 float left_top = 0.49 + abs(uv.x - 0.68) * 1.5;
 float right_top = 0.39 + abs(uv.x - 0.86) * 1.8;
 float silhouettes = max(tower(uv, 0.68, 0.027, left_top), tower(uv, 0.86, 0.03, right_top));
 float broken_wall = 0.67 + step(0.55, fract(uv.x * 55.0)) * 0.015;
 silhouettes = max(silhouettes, tower(uv, 0.76, 0.12, broken_wall));
 float arch_x = abs((uv.x - 0.762) / 0.021);
 float arch = step(arch_x, 1.0) * smoothstep(0.75 - sqrt(max(0.0, 1.0 - arch_x * arch_x)) * 0.05, 0.752, uv.y);
 silhouettes *= 1.0 - arch;
 if (map_theme == 1) {
  float bridge = step(abs(uv.x - 0.77), 0.17) * smoothstep(0.64, 0.645, uv.y);
  float bridge_arches = step(0.32, abs(fract((uv.x - 0.6) * 12.0) - 0.5)) * step(0.74, uv.y);
  silhouettes = max(tower(uv, 0.64, 0.014, 0.50), tower(uv, 0.91, 0.018, 0.55));
  silhouettes = max(silhouettes, bridge * (1.0 - bridge_arches));
 } else if (map_theme == 2) {
  float crenellation = 0.62 + step(0.5, fract(uv.x * 40.0)) * 0.025;
  silhouettes = max(silhouettes, tower(uv, 0.77, 0.18, crenellation));
 } else if (map_theme == 3) {
  float spire = tower(uv, 0.77, 0.045, 0.28 + abs(uv.x - 0.77) * 2.2);
  silhouettes = max(silhouettes, spire);
 }
 float distance_haze = smoothstep(0.45, 1.0, uv.y) * (0.45 + haze * 0.2);
 sky = mix(sky, vec3(0.024, 0.032, 0.045), silhouettes * (0.7 - distance_haze));
 sky += accent * 0.028 * pow(haze, 3.0) * smoothstep(0.55, 1.0, uv.y);
 vec2 dust_uv = uv * vec2(105.0, 65.0) + vec2(TIME * 0.2, -TIME * 0.35);
 vec2 cell = floor(dust_uv);
 float seed = fract(sin(dot(cell, vec2(127.1, 311.7))) * 43758.5453);
 float dust = exp(-length(fract(dust_uv) - 0.5) * 35.0) * step(0.985, seed);
 sky += accent * dust * 0.65;
 if (map_theme == 1) {
  sky = sky * vec3(1.18, 0.82, 0.64) + vec3(0.06, 0.018, 0.004) * haze * smoothstep(0.35, 1.0, uv.y);
  sky += vec3(0.8, 0.23, 0.035) * dust * 0.65;
 } else if (map_theme == 2) {
  sky *= vec3(0.68, 0.85, 1.2);
  vec2 rain_uv = uv * vec2(170.0, 25.0) + vec2(TIME * 0.6, TIME * 18.0);
  float rain = step(0.992, fract(sin(floor(rain_uv.x) * 127.1) * 43758.5)) * pow(max(0.0, sin(rain_uv.y)), 18.0);
  sky += vec3(0.12, 0.16, 0.22) * rain;
 } else if (map_theme == 3) {
  sky = sky * vec3(1.05, 0.65, 1.25) + vec3(0.055, 0.014, 0.045) * moon;
  sky += vec3(0.8, 0.32, 0.2) * dust;
 }
 if (darkness) { sky *= 0.55; }
 sky *= 1.0 - smoothstep(0.3, 0.85, length(uv - 0.5)) * 0.6;
 COLOR = vec4(sky, 1.0);
}
