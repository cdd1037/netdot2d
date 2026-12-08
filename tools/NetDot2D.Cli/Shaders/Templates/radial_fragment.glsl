
bool inside=false;
for (int i=1; i<7 && i+1<int(s2_values.x); ++i) {
    vec2 a=mask01.xy;
    vec2 b=s2_point(i);
    vec2 c=s2_point(i+1);
    if (s2_cross(b-a,c-a)>0.0 && s2_cross(b-a,s2_local-a)>=0.0
        && s2_cross(c-b,s2_local-b)>=0.0 && s2_cross(a-c,s2_local-c)>=0.0) inside=true;
}
if (!inside) discard;
