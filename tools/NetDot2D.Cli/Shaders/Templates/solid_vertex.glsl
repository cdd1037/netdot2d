#version 450
#define PI 3.14159265358979323846
#define TAU 6.28318530717958647692
#define E 2.71828182845904523536

layout(set=1,binding=0,std140) uniform SolidCanvas {vec4 canvas; vec4 basis;};
layout(location=0) in vec4 vertex;
layout(location=0) out float coverage;
void main(){
 vec2 p=(mat2(basis.xy,basis.zw)*vertex.xy+canvas.zw)/canvas.xy;
 gl_Position=vec4(2*p.x-1,1-2*p.y,0,1);
 coverage=vertex.z;
}
