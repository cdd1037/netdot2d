
vec2 s2_point(int i) {
    vec4 pair=s2_vectors[i/2];
    return i%2==0?pair.xy:pair.zw;
}
float s2_cross(vec2 a,vec2 b){return a.x*b.y-a.y*b.x;}
