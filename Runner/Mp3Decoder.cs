#if NETDOT2D_AUDIO
using System.Runtime.InteropServices;

namespace NetDot2D.Runtime;

/// <summary>Each voice borrows the compressed MP3 and decodes small float blocks.</summary>
internal sealed unsafe partial class Mp3Decoder : IDisposable
{
    private const string Library="netdot2d_audio";
    private GCHandle _source;
    private nint _handle;

    public Mp3Decoder(byte[] source,out int rate,out int channels,out int frames)
    {
        _source=GCHandle.Alloc(source,GCHandleType.Pinned);
        try
        {
            _handle=s2_mp3_open(_source.AddrOfPinnedObject(),source.Length,out rate,out channels,out frames);
            if(_handle==0)throw new InvalidDataException("invalid or unsupported MPEG audio stream");
        }
        catch(EntryPointNotFoundException error)
        {
            Dispose();
            throw new NotSupportedException("MP3 playback requires an audio bridge built with NETDOT2D_MP3=ON",error);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public int Read(float* samples,int frames)=>s2_mp3_read(_handle,samples,frames);
    public void Seek(int frame)
    {
        if(s2_mp3_seek(_handle,frame)==0)throw new InvalidDataException("MP3 seek failed");
    }
    public void Dispose()
    {
        try
        {
            if(_handle!=0){s2_mp3_close(_handle);_handle=0;}
        }
        finally
        {
            if(_source.IsAllocated)_source.Free();
        }
    }

    [LibraryImport(Library)] private static partial nint s2_mp3_open(nint source,int length,out int rate,out int channels,out int frames);
    [LibraryImport(Library)] private static partial int s2_mp3_read(nint handle,float* output,int frames);
    [LibraryImport(Library)] private static partial int s2_mp3_seek(nint handle,int frame);
    [LibraryImport(Library)] private static partial void s2_mp3_close(nint handle);
}
#endif
