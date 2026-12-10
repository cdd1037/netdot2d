using System.Runtime.InteropServices;

namespace NetDot2D.Native;

internal static class NativePng
{
    [DllImport(BridgeContract.LibraryName,EntryPoint="s2_png_open",CallingConvention=CallingConvention.Cdecl)]
    internal static extern unsafe nint Open(byte* source,int length,out int width,out int height,out int channels);
    [DllImport(BridgeContract.LibraryName,EntryPoint="s2_png_read",CallingConvention=CallingConvention.Cdecl)]
    internal static extern unsafe int Read(nint reader,byte* pixels,int length);
    [DllImport(BridgeContract.LibraryName,EntryPoint="s2_png_close",CallingConvention=CallingConvention.Cdecl)]
    internal static extern void Close(nint reader);
    [DllImport(BridgeContract.LibraryName,EntryPoint="s2_png_encode",CallingConvention=CallingConvention.Cdecl)]
    internal static extern unsafe nint Encode(byte* pixels,int width,int height,int channels,out int length);
    [DllImport(BridgeContract.LibraryName,EntryPoint="s2_png_release",CallingConvention=CallingConvention.Cdecl)]
    internal static extern void Release(nint data);
}
