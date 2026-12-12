using System.Runtime.InteropServices;

namespace NetDot2D.Native;

internal static unsafe partial class OgvNative
{
    [LibraryImport(BridgeContract.LibraryName, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint s2_ogv_open_v2(string path, int audio, out int width, out int height, out int rate, out int channels);
    [LibraryImport(BridgeContract.LibraryName, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint s2_ogv_open_slice(string path, long offset, long length, int audio, out int width, out int height, out int rate, out int channels);
    internal static unsafe nint OpenReader(NativeReadStream reader, int audio, out int width, out int height, out int rate, out int channels)
        => s2_ogv_open_reader(NativeReadStream.Callback, reader.Context, reader.Length, audio, out width, out height, out rate, out channels);
    [LibraryImport(BridgeContract.LibraryName)] internal static unsafe partial nint s2_ogv_open_reader(
        delegate* unmanaged[Cdecl]<nint,long,byte*,int,int> readAt,nint context,long length,int audio,out int width,out int height,out int rate,out int channels);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_ogv_next(nint decoder, out double start, out double duration);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_ogv_rgba(nint decoder, byte* output, int length);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_ogv_close(nint decoder);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_ogv_read_audio(nint decoder, float* output, int frames);
}
