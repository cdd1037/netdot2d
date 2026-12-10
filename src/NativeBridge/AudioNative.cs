using System.Runtime.InteropServices;

namespace NetDot2D.Native;

internal static unsafe partial class AudioNative
{
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_audio_open();
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_audio_error();
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_audio_driver();
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_audio_queued(nint stream);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial double s2_audio_device_buffer_time(nint stream);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_audio_put(nint stream,float* data,int frames);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_audio_close(nint stream);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial nint s2_vorbis_open(byte* src,int size,out int rate,out int channels,out int frames);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_vorbis_read(nint decoder,float* output,int channels,int frames);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial int s2_vorbis_seek(nint decoder,uint frame);
    [LibraryImport(BridgeContract.LibraryName)] internal static partial void s2_vorbis_close(nint decoder);
    internal static IOException Error(string step)=>new($"SDL audio {step}: {Gpu.String(s2_audio_error())}");
}
