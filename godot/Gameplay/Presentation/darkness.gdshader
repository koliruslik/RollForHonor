shader_type canvas_item;
render_mode unshaded;
uniform vec4 sources[32];
uniform int source_count = 0;
uniform vec2 viewport_size = vec2(1920.0, 1080.0);
void fragment() {
 vec2 pixel = UV * viewport_size;
 float reveal = 0.0;
 for (int i = 0; i < source_count; i++) {
  vec2 offset = (pixel - sources[i].xy) / max(sources[i].zw, vec2(1.0));
  reveal = max(reveal, 1.0 - smoothstep(0.65, 1.0, length(offset)));
 }
 COLOR = vec4(0.008, 0.01, 0.018, 1.0 - reveal);
}
