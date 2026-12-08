#version 450
#define PI 3.14159265358979323846
#define TAU 6.28318530717958647692
#define E 2.71828182845904523536

layout(set=3,binding=0,std140) uniform SolidPaint {vec4 tint;};
layout(location=0) in float coverage;
layout(location=0) out vec4 color;
void main(){ color=vec4(tint.rgb, tint.a * coverage); }
