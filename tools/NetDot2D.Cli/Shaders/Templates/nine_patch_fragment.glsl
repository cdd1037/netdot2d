vec2 pixel=UV*patch_target.xy;
bool center_x,center_y;
float x=s2_patch_axis(pixel.x,patch_target.x,patch_source.z,patch_insets.x,patch_insets.z,patch_modes.x,center_x);
float y=s2_patch_axis(pixel.y,patch_target.y,patch_source.w,patch_insets.y,patch_insets.w,patch_modes.y,center_y);
if(patch_target.z==0.0 && center_x && center_y) discard;
COLOR=texture(TEXTURE,(patch_source.xy+vec2(x,y))/vec2(textureSize(TEXTURE,0)))*s2_tint;
