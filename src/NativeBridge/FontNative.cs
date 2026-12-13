using System.Runtime.InteropServices;

namespace NetDot2D.Native;

internal static unsafe partial class FontNative
{
    [LibraryImport(BridgeContract.LibraryName,StringMarshalling=StringMarshalling.Utf8)] internal static partial nint s2_font_open_file(string path,int point,int index,int limit,out int bytes);
    [LibraryImport(BridgeContract.LibraryName,StringMarshalling=StringMarshalling.Utf8)] internal static partial nint s2_font_open_slice(string path,long offset,long length,int point,int index,int limit,out int bytes);
    [LibraryImport(BridgeContract.LibraryName)] internal static unsafe partial nint s2_font_open_reader(
        delegate* unmanaged[Cdecl]<nint,long,byte*,int,int> readAt,nint context,long length,int point,int index,int limit,out int bytes);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_font_has_char(nint font,uint unicode);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_font_close(nint font);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_font_size(nint font,int point);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_font_metrics(nint font,out int asc,out int desc);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_font_measure(nint font,byte* text,int bytes);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_font_paint(nint font,byte* text,int bytes,int x,int y,int w,int h,byte* rgba);
}

internal static unsafe partial class FontNative
{
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_font_measure_fit_bold(nint face,byte* text,int length,int limit,int strength);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_font_measure_fit(nint font,byte* text,int bytes,int limit);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_font_canvas_paint_26_6(nint font,byte* text,int bytes,int x26_6,int y,
        int w,int h,byte* rgba,int limit,int radius,int embolden);
}

internal static unsafe partial class FontNative
{
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_font_system_profile(nint face,int noBitmaps,int subpixel);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_font_chain(nint* faces,int count);
    [LibraryImport(BridgeContract.LibraryName,StringMarshalling=StringMarshalling.Utf8)]
    internal static partial nint s2_font_with_system_fallback(nint font,string locale);
}
