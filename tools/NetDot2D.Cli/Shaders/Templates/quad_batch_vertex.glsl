#version 450

// SDL's Vulkan backend gives each uniform slot a 4 KiB descriptor range.
// 42 quads × 96 B + 16 B viewport = 4048 B. Keep in sync with gpu.c.
struct Quad {
    vec4 rect;
    vec4 basis;
    vec4 offset;
    vec4 uv;
    vec4 clip;
    vec4 tint;
};
layout(set=1,binding=0,std140) uniform Quads0 { vec4 viewport; Quad q0[42]; };
layout(set=1,binding=1,std140) uniform Quads1 { vec4 unused1; Quad q1[42]; };
layout(set=1,binding=2,std140) uniform Quads2 { vec4 unused2; Quad q2[42]; };
layout(set=1,binding=3,std140) uniform Quads3 { vec4 unused3; Quad q3[42]; };
layout(location=0) out vec2 uv;
layout(location=1) flat out vec4 tint;
layout(location=2) flat out vec4 clip_uv;

void main() {
    int id=gl_InstanceIndex;
    Quad q;
    if(id<42) q=q0[id];
    else if(id<84) q=q1[id-42];
    else if(id<126) q=q2[id-84];
    else q=q3[id-126];

    const vec2 corners[6]=vec2[6](vec2(0,0),vec2(1,0),vec2(0,1),vec2(0,1),vec2(1,0),vec2(1,1));
    vec2 corner=corners[gl_VertexIndex];
    vec2 vertex=q.rect.xy+corner*q.rect.zw;
    uv=q.uv.xy+corner*q.uv.zw;
    tint=q.tint;
    clip_uv=q.clip;
    vec2 p=(mat2(q.basis.xy,q.basis.zw)*vertex+q.offset.xy)/viewport.xy;
    gl_Position=vec4(2*p.x-1,1-2*p.y,0,1);
}
