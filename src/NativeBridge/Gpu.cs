using System.Runtime.InteropServices;

namespace NetDot2D.Native;

internal static unsafe partial class Gpu
{
    // SDL_GPUTextureFormat values carried by the bridge's canvas-format API.
    internal const int Rgba8Unorm=4;
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_cursor_shape(nint h,int shape);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_cursor_texture(nint h,int shape,byte* rgba,int w,int hgt,int x,int y);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_error();
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_driver(nint h);
    [LibraryImport(BridgeContract.LibraryName,StringMarshalling=StringMarshalling.Utf8)]
    internal static partial nint s2_open_root(int w,int h,int live,uint rgb,int backend,string title,int resizable);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_close(nint h);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_open_offscreen(nint root,int width,int height);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_target(nint h);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_clear_rgb(nint h,float r,float g,float b);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_target_transparent(nint h,int transparent);
    [LibraryImport(BridgeContract.LibraryName,StringMarshalling=StringMarshalling.Utf8)] internal static partial nint s2_open_child(nint root,nint owner,string title,int x,int y,int w,int h,int borderless);
    [LibraryImport(BridgeContract.LibraryName,StringMarshalling=StringMarshalling.Utf8)] internal static partial nint s2_open_alpha_child(nint root,nint owner,string title,int x,int y,int w,int h,int borderless);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_child_relationship(nint h,nint owner,int modal);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_child_visible(nint h,int visible);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_child_bordered(nint h,int bordered);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_child_raise(nint h);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_texture(nint h,int w,int ht,byte* rgba);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_update_texture(nint h,nint texture,int w,int ht,byte* rgba);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_read_texture_rgba(nint h,nint texture,int w,int ht,byte* rgba);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_free_texture(nint h,nint t);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_pipeline_v2(nint h,byte* v,int vsz,byte* f,int fsz,int mode,int instanced);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_pipeline_v3(nint h,byte* v,int vsz,byte* f,int fsz,int mode,int instanced,int extra);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_free_pipeline(nint h,nint p);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_pipeline_v4(nint h,byte* v,int vsz,byte* f,int fsz,int mode,int instanced,int extra,int format);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_begin_v2(nint h,int allowDirect);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_canvas_format(nint h);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_clip_group_begin(nint h,int width,int height);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_clip_group_end(nint h);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_draw_rounded_mask(nint h,nint pipe,nint mesh,int vertices,int elements,
        float* basis,float* origin,float* colors,int x,int y,int width,int height);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_resume_offscreen(nint h);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_abort_frame(nint h);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_scissor(nint h,int x,int y,int w,int height);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_window_extent(nint h,out int pixelsX,out int pixelsY,out int pointsX,out int pointsY);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_draw_region(nint h,nint p,nint t,float* rect,float* paint,float* affine,float* uv,float* clip,int linear);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_draw_vectors(nint h,nint p,nint t,float* rect,float* paint,float* affine,float* uv,float* clip,int linear);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_draw_samplers(nint h,nint p,nint t,float* rect,float* paint,float* affine,float* uv,float* clip,int linear,int vectors,nint* extra,int count,uint linearBits);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_screen_texture(nint h,int mipFilter);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_copy_screen(nint h,int x,int y,int width,int height,int full);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_draw_canvas_v2(nint h,nint p,nint t,float* rect,float* paint,float* affine,float* uv,float* clip,int linear,int vectors,nint* extra,int count,uint linearBits,int repeat);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_draw_affine(nint h,nint p,nint t,float* rect,float* paint,float* affine);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_draw_quad_batch(nint h,nint pipeline,nint texture,float* quads,int count,int linear,int repeat);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_tiles(nint h,float* instances,int count);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_free_tiles(nint h,nint buffer);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_draw_tiles_v2(nint h,nint p,nint texture,nint buffer,int start,int count,float* affine,float* tint);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_draw_solid(nint h,nint pipeline,nint buffer,int start,int count,float* affine,float* tint);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_rounded_buffer(nint h,float* vertices,int n,ushort* indices,int elements);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_draw_rounded(nint h,nint pipe,nint mesh,int vertices,int elements,int count,float* basis,float* origins,float* colors);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_end(nint h,byte* readback);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_window_string(nint h,int title);
    [LibraryImport(BridgeContract.LibraryName,StringMarshalling=StringMarshalling.Utf8)] internal static partial int s2_window_title(nint h,string title);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_window_screen(nint h,int fromRect,int x,int y,int w,int height);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial float s2_window_screen_info(nint h,int screen,int* rect);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_window_read(nint h,int* state);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_window_write(nint h,int operation,int a,int b);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_global_mouse(float* xy);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_warp_mouse(nint h,float x,float y);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_window_icon(nint h,int w,int height,byte* rgba);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_window_handle(nint h);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_pump_live(delegate* unmanaged[Cdecl]<nint,void> frame,nint context);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_poll_queued(nint h,float* xy,int* codes,out nint text,out uint windowId);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_poll_v9(nint h,float* xy,int* codes,out nint text,out uint windowId);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_clipboard_get();
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_clipboard_free(nint text);
    [LibraryImport(BridgeContract.LibraryName,StringMarshalling=StringMarshalling.Utf8)] internal static partial int s2_clipboard_set(string text);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_text_area(nint h,int x,int y,int height);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_text_reset(nint h);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_text_session(nint h,int enabled);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_resize(nint h,int w,int ht);
    internal static string String(nint p)=>Marshal.PtrToStringUTF8(p)??"unknown";
    internal static IOException Fail(string call)=>new($"SDL3 GPU {call}: {String(s2_error())}");
}
