// Corners retain their source size; the strip between them stretches or repeats.
float s2_patch_axis(float pixel,float dst,float src,float start,float end,float mode,out bool center){
    float a=min(start,dst), b=max(a,dst-end);
    center=pixel>=a && pixel<b;
    if(pixel<a) return pixel;
    if(pixel>=b) return src-dst+pixel;
    float middle=src-start-end;
    if(mode==1.0) return start+mod(pixel-a,middle);
    float length=b-a;
    if(mode==2.0){
        float count=max(1.0,floor(length/middle+0.5));
        float tile=length/count;
        return start+mod(pixel-a,tile)*(middle/tile);
    }
    return start+(pixel-a)*(middle/length);
}
