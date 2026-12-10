using System.Runtime.InteropServices;

namespace NetDot2D.Native;

internal static unsafe partial class Mp3Native
{
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_mp3_open(nint source,int length,out int rate,out int channels,out int frames);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_mp3_read(nint handle,float* output,int frames);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_mp3_seek(nint handle,int frame);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_mp3_close(nint handle);
}
