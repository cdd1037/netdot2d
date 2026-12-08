shader_type canvas_item;
render_mode unshaded;
uniform float gain = 1.0;
uniform float shift = 0.0;
void vertex() {
    VERTEX.x += shift;
}
void fragment() {
    COLOR.rgb *= gain;
}
