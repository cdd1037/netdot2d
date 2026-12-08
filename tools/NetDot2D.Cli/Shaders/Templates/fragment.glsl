#version 450
#define PI 3.14159265358979323846
#define TAU 6.28318530717958647692
#define E 2.71828182845904523536

layout(set=2,binding=0) uniform sampler2D TEXTURE;
layout(set=3,binding=0,std140) uniform Paint {vec4 s2_tint; vec4 s2_values; vec4 s2_clip;@@MEMBERS@@};
layout(location=0) in vec2 s2_uv;
layout(location=1) in vec4 s2_color;
layout(location=0) out vec4 s2_out;
vec2 UV; vec4 COLOR;
@@SAMPLERS@@@@VARYINGS@@@@DEFS@@void s2_user(){
#line @@LINE@@
@@BODY@@
#line 10000
}
void main(){
 UV=all(lessThanEqual(s2_clip.xy,s2_clip.zw))?clamp(s2_uv,s2_clip.xy,s2_clip.zw):s2_uv;
 COLOR=texture(TEXTURE,UV)*s2_color@@TINT@@;
 s2_user();
 s2_out=COLOR;
}
