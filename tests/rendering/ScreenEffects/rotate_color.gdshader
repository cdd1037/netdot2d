shader_type canvas_item;
render_mode unshaded;
uniform sampler2D snapshot : hint_screen_texture, filter_nearest, repeat_disable;
void fragment() {
    vec4 color = texture(snapshot, SCREEN_UV);
    COLOR = vec4(color.b, color.r, color.g, color.a);
}
