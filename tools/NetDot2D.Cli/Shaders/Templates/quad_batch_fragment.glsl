#version 450
layout(set=2,binding=0) uniform sampler2D source_texture;
layout(location=0) in vec2 uv;
layout(location=1) flat in vec4 tint;
layout(location=2) flat in vec4 clip_uv;
layout(location=0) out vec4 output_color;

void main() {
    vec2 sample_uv=all(lessThanEqual(clip_uv.xy,clip_uv.zw)) ? clamp(uv,clip_uv.xy,clip_uv.zw) : uv;
    output_color=texture(source_texture,sample_uv)*tint;
}
