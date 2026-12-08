#version 450
#define PI 3.14159265358979323846
#define TAU 6.28318530717958647692
#define E 2.71828182845904523536

layout(set=1,binding=0,std140) uniform Geometry {vec4 s2_rect; vec4 s2_canvas; vec4 s2_values; vec4 s2_basis; vec4 s2_uv_rect;@@MEMBERS@@};
layout(location=0) out vec2 s2_uv;
layout(location=1) out vec4 s2_color;
vec2 VERTEX; vec2 UV; vec4 COLOR;
@@VARYINGS@@@@DEFS@@void s2_user(){
#line @@LINE@@
@@BODY@@
#line 10000
}
void main(){
 const vec2 corners[6]=vec2[6](vec2(0,0),vec2(1,0),vec2(0,1),vec2(0,1),vec2(1,0),vec2(1,1));
 vec2 corner=corners[gl_VertexIndex];
 UV=s2_uv_rect.xy+corner*s2_uv_rect.zw;VERTEX=s2_rect.xy+corner*s2_rect.zw;COLOR=@@COLOR@@;
 s2_user();
 s2_uv=UV;s2_color=COLOR;
 vec2 p=(mat2(s2_basis.xy,s2_basis.zw)*VERTEX+s2_canvas.zw)/s2_canvas.xy;
 gl_Position=vec4(2*p.x-1,1-2*p.y,0,1);
}
