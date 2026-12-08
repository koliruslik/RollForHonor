shader_type spatial;
uniform vec4 ground_color : source_color = vec4(0.16, 0.19, 0.17, 1.0);
uniform int weather = 0;
uniform float coverage = 0.6;
uniform bool paved = false;
varying vec3 world_position;
varying vec3 world_normal;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
 vec2 i = floor(p); vec2 f = fract(p); f = f * f * (3.0 - 2.0 * f);
 return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0)), f.x), f.y);
}
void vertex() { world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; world_normal = normalize(MODEL_NORMAL_MATRIX * NORMAL); }
void fragment() {
 vec2 p = world_position.xz;
 vec2 warped = p * 0.14 + vec2(noise(p * 0.075 + 13.0), noise(p * 0.09 - 9.0)) * 1.8;
 float terrain = noise(warped) * 0.65 + noise(warped * 2.1 + 7.0) * 0.35;
 float mask = smoothstep(0.52 - coverage * 0.18, 0.68 - coverage * 0.18, terrain);
 float top = smoothstep(0.5, 0.9, world_normal.y);
 ALBEDO = ground_color.rgb;
 if (paved) {
  vec2 course = vec2(p.x / 3.2 + mod(floor(p.y / 1.8), 2.0) * 0.5, p.y / 1.8);
  vec2 edge = min(fract(course), 1.0 - fract(course));
  float joint = 1.0 - smoothstep(0.008, 0.022, min(edge.x, edge.y));
  float stone_tone = mix(0.92, 1.07, hash(floor(course)));
  ALBEDO *= mix(stone_tone, 0.62, joint * top);
 }
 vec3 stone_color = ALBEDO;
 ROUGHNESS = 0.95;
 NORMAL_MAP = vec3(0.5, 0.5, 1.0);
 if (weather == 2) {
  vec2 cell_id = floor(p / 5.0);
  vec2 center = (vec2(hash(cell_id + 3.0), hash(cell_id + 17.0)) - 0.5) * 0.3;
  vec2 local = fract(p / 5.0) - 0.5 - center;
  vec2 radius = vec2(0.18 + hash(cell_id + 29.0) * 0.14, 0.12 + hash(cell_id + 41.0) * 0.13);
  float shape = length(local / radius) + (noise(p * 1.8) - 0.5) * 0.18;
  float pool = (1.0 - smoothstep(0.82, 1.0, shape)) * step(hash(cell_id + 57.0), coverage * 0.42);
  float puddle = pool * top * coverage;
  ALBEDO *= mix(0.96, 0.80, puddle);
  ROUGHNESS = mix(0.9, 0.18, puddle);
  METALLIC = 0.0;
  EMISSION = vec3(0.025, 0.035, 0.045) * puddle * 0.2;
  SPECULAR = 0.7;
  vec2 cell = floor(p * 0.65);
  float phase = fract(TIME * 0.7 + hash(cell));
  vec2 offset = fract(p * 0.65) - vec2(0.5);
  float ripple = sin((length(offset) - phase * 0.7) * 90.0) * exp(-abs(length(offset) - phase * 0.7) * 30.0) * (1.0 - phase);
  NORMAL_MAP = normalize(vec3(offset * ripple * puddle * 0.035, 1.0)) * 0.5 + 0.5;
 } else if (weather == 5) {
  float snow = clamp((coverage + (terrain - 0.5) * 0.18) * top, 0.0, 1.0);
  ALBEDO = mix(stone_color, vec3(0.77, 0.82, 0.88), snow);
  ROUGHNESS = 0.88;
 } else if (weather == 3) {
  ALBEDO = mix(stone_color, vec3(0.22, 0.205, 0.195), mask * coverage * top);
 }
}
