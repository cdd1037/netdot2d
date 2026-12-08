shader_type canvas_item;
render_mode unshaded, blend_add;
uniform float gain : hint_range(-1,1,0.01) = 0.25;
uniform float amount = 2.5e-2;
uniform float left_edge = -.5;
uniform float right_edge = .5;
uniform float fifth = 2;
uniform int flags = -2147483648;
uniform bool active = true;
uniform vec2 shift = vec2(0.125);
uniform vec3 levels = vec3(0.1, 0.2, 0.3);
uniform vec4 tint : source_color = vec4(0.5, 0.6, 0.7, 0.8);
uniform sampler2D source : filter_nearest, repeat_disable;
uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;
varying vec2 canvas_uv;
const int smallest = -2147483648;
const bool mask = true;
const float offset = +.025;
vec2 to_canvas(vec2 position) {
    return (CANVAS_MATRIX * MODEL_MATRIX * vec4(position, 0., 1.)).xy;
}
vec4 apply_mask(vec4 pixel) {
    if (mask && pixel.a == 0.0) { discard; }
    return pixel;
}
vec4 read_tint(vec2 pos) {
    return apply_mask(texture(source, pos) * tint);
}
void vertex() {
    canvas_uv = to_canvas(VERTEX) + shift;
}
void fragment() {
    vec4 color = read_tint(UV) * textureLod(screen, SCREEN_UV, 1.0);
    if (active && flags == smallest) {
        color.rgb *= levels + vec3(gain + amount + fifth + offset + right_edge - left_edge + TIME);
    }
    COLOR *= color + vec4(canvas_uv, 0., 0.) * .0001;
}
