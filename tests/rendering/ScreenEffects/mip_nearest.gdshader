shader_type canvas_item;
render_mode unshaded;
uniform sampler2D snapshot : hint_screen_texture, filter_nearest_mipmap, repeat_disable;
void fragment() {
    COLOR = textureLod(snapshot, SCREEN_UV, 1.0);
}
