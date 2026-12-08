#version 450
#define PI 3.14159265358979323846
#define TAU 6.28318530717958647692
#define E 2.71828182845904523536

layout(set=1,binding=0,std140) uniform TileCanvas {vec4 canvas; vec4 basis;};
layout(location=0) in vec4 rect;
layout(location=1) in vec4 tex_region;
layout(location=0) out vec2 s2_uv;
layout(location=1) out vec4 s2_color;
void main(){
 const vec2 corners[6]=vec2[6](vec2(0,0),vec2(1,0),vec2(0,1),vec2(0,1),vec2(1,0),vec2(1,1));
 vec2 corner=corners[gl_VertexIndex];
 s2_uv=tex_region.xy+corner*tex_region.zw;
 s2_color=vec4(1);
 vec2 local=rect.xy+corner*rect.zw;
 vec2 p=(mat2(basis.xy,basis.zw)*local+canvas.zw)/canvas.xy;
 gl_Position=vec4(2*p.x-1,1-2*p.y,0,1);
}
