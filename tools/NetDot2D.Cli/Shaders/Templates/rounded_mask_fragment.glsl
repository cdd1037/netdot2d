#version 450
layout(set=2,binding=0) uniform sampler2D groupImage;
layout(set=3,binding=0,std140) uniform GroupBounds { ivec4 bounds; };
layout(location=0) in vec4 ink;
layout(location=0) out vec4 frag;
void main(){
    ivec2 p=ivec2(gl_FragCoord.xy)-bounds.xy;
    if(any(lessThan(p,ivec2(0)))||any(greaterThanEqual(p,bounds.zw)))discard;
    // The group is premultiplied. Apply the mask once to both RGB and alpha.
    frag=texelFetch(groupImage,p,0)*ink.a;
}
