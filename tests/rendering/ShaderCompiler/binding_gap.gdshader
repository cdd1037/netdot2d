shader_type canvas_item;
render_mode unshaded;
uniform sampler2D first : filter_nearest;
uniform sampler2D unused_middle : filter_nearest;
uniform sampler2D last : filter_nearest;
uniform vec4 tint : source_color = vec4(0.5, 0.25, 1.0, 1.0);
void fragment() {
    COLOR = vec4((texture(first, UV).rgb + texture(last, UV).rgb) * tint.rgb, 1.0);
}
