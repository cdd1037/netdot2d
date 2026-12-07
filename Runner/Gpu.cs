using System.Runtime.InteropServices;
namespace Slim2D.Runner;
internal static unsafe partial class Gpu
{
    private const string Lib="slim2d_gpu";
    [LibraryImport(Lib)] internal static partial nint s2_error();
    [LibraryImport(Lib)] internal static partial nint s2_driver(nint h);
    [LibraryImport(Lib)] internal static partial nint s2_open(int w,int h,int live);
    [LibraryImport(Lib)] internal static partial void s2_close(nint h);
    [LibraryImport(Lib)] internal static partial nint s2_texture(nint h,int w,int ht,byte* rgba);
    [LibraryImport(Lib)] internal static partial void s2_free_texture(nint h,nint t);
    [LibraryImport(Lib)] internal static partial nint s2_pipeline_v2(nint h,byte* v,int vsz,byte* f,int fsz,int mode,int instanced);
    [LibraryImport(Lib)] internal static partial void s2_free_pipeline(nint h,nint p);
    [LibraryImport(Lib)] internal static partial int s2_begin(nint h);
    [LibraryImport(Lib)] internal static partial void s2_scissor(nint h,int x,int y,int w,int height);
    [LibraryImport(Lib)] internal static partial void s2_pixel_size(nint h,out int w,out int height);
    [LibraryImport(Lib)] internal static partial void s2_draw_region(nint h,nint p,nint t,float* rect,float* paint,float* affine,float* uv,float* clip,int linear);
    [LibraryImport(Lib)] internal static partial void s2_draw_vectors(nint h,nint p,nint t,float* rect,float* paint,float* affine,float* uv,float* clip,int linear);
    [LibraryImport(Lib)] internal static partial void s2_draw_affine(nint h,nint p,nint t,float* rect,float* paint,float* affine);
    [LibraryImport(Lib)] internal static partial nint s2_tiles(nint h,float* instances,int count);
    [LibraryImport(Lib)] internal static partial void s2_free_tiles(nint h,nint buffer);
    [LibraryImport(Lib)] internal static partial void s2_draw_tiles_v2(nint h,nint p,nint texture,nint buffer,int start,int count,float* affine,float* tint);
    [LibraryImport(Lib)] internal static partial int s2_end(nint h,byte* readback);
    [LibraryImport(Lib)] internal static partial nint s2_window_string(nint h,int title);
    [LibraryImport(Lib,StringMarshalling=StringMarshalling.Utf8)] internal static partial int s2_window_title(nint h,string title);
    [LibraryImport(Lib)] internal static partial int s2_window_screen(nint h,int fromRect,int x,int y,int w,int height);
    [LibraryImport(Lib)] internal static partial float s2_window_screen_info(nint h,int screen,int* rect);
    [LibraryImport(Lib)] internal static partial void s2_window_read(nint h,int* state);
    [LibraryImport(Lib)] internal static partial int s2_window_write(nint h,int operation,int a,int b);
    [LibraryImport(Lib)] internal static partial nint s2_window_handle(nint h);
    [LibraryImport(Lib)] internal static partial int s2_poll_v6(nint h,float* xy,int* codes,out nint text);
    [LibraryImport(Lib)] internal static partial nint s2_clipboard_get();
    [LibraryImport(Lib)] internal static partial void s2_clipboard_free(nint text);
    [LibraryImport(Lib,StringMarshalling=StringMarshalling.Utf8)] internal static partial int s2_clipboard_set(string text);
    [LibraryImport(Lib)] internal static partial int s2_text_session(nint h,int enabled);
    [LibraryImport(Lib)] internal static partial int s2_resize(nint h,int w,int ht);
    internal static string String(nint p)=>Marshal.PtrToStringUTF8(p)??"unknown";
    internal static IOException Fail(string call)=>new($"SDL3 GPU {call}: {String(s2_error())}");
}
