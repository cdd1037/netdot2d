#version 450
layout(set=1,binding=0,std140) uniform RoundedCanvas {
    vec4 canvas;
    vec4 basis;
    vec4 origins[64];
};
layout(set=1,binding=1,std140) uniform RoundedColors {
    vec4 face;
    vec4 border;
};
layout(location=0) in vec4 vertex;
layout(location=0) out vec4 ink;
void main(){
    vec2 p=(mat2(basis.xy,basis.zw)*vertex.xy+origins[gl_InstanceIndex].xy)/canvas.xy;
    gl_Position=vec4(2*p.x-1,1-2*p.y,0,1);
    ink=mix(face,border,vertex.z);
    ink.a*=vertex.w;
}
