using System.Runtime.InteropServices;

namespace NetDot2D.Native;

internal static class NativeStillImage
{
    [DllImport(BridgeContract.LibraryName,EntryPoint="s2_jpeg_decode",CallingConvention=CallingConvention.Cdecl)]
    internal static extern nint DecodeJpeg([In] byte[] data,int length,out int width,out int height,out int channels);
    [DllImport(BridgeContract.LibraryName,EntryPoint="s2_webp_decode",CallingConvention=CallingConvention.Cdecl)]
    internal static extern nint DecodeWebp([In] byte[] data,int length,out int width,out int height,out int channels);
    [DllImport(BridgeContract.LibraryName,EntryPoint="s2_svg_decode",CallingConvention=CallingConvention.Cdecl)]
    internal static extern nint DecodeSvg([In] byte[] data,int length,float scale,out int width,out int height,out int channels);
    [DllImport(BridgeContract.LibraryName,EntryPoint="s2_image_release",CallingConvention=CallingConvention.Cdecl)]
    internal static extern void Release(nint pixels);
}
