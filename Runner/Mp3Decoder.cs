#if NETDOT2D_AUDIO
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NetDot2D.Runtime;

/// <summary>Optional Linux LP64 mpg123 decoder. Each voice shares immutable compressed bytes and decodes a small float block.</summary>
internal sealed unsafe partial class Mp3Decoder : IDisposable
{
    private const string Library="libmpg123.so.0";
    private const int Float32=0x200,AnyChannel=3, Ok=0, Done=-12;
    private static readonly Lazy<int> Init=new(mpg123_init);
    private readonly byte[] _data;
    private int _cursor;
    private GCHandle _self;
    private nint _handle;
    public Mp3Decoder(byte[] source,out int rate,out int channels,out int frames)
    {
        if(!OperatingSystem.IsLinux()||!Environment.Is64BitProcess)
            throw new NotSupportedException("MP3 playback currently requires 64-bit Linux with libmpg123.so.0");
        _data=source;
        try
        {
            if(Init.Value!=Ok)throw new InvalidDataException("cannot initialize mpg123");
            _handle=mpg123_new(0,out _);
            if(_handle==0)throw new InvalidDataException("cannot allocate MP3 decoder");
            _self=GCHandle.Alloc(this);
            if(mpg123_format_none(_handle)!=Ok)throw BadFormat();
            mpg123_rates(out var rates,out var count);
            for(nuint i=0;i<count;i++)if(mpg123_format(_handle,rates[i],AnyChannel,Float32)!=Ok)throw BadFormat();
            if(mpg123_replace_reader_handle(_handle,&ReadInput,&SeekInput,0)!=Ok||
                mpg123_open_handle(_handle,GCHandle.ToIntPtr(_self))!=Ok||
                mpg123_getformat(_handle,out long nativeRate,out channels,out var encoding)!=Ok||
                encoding!=Float32||nativeRate is <8000 or >192000||channels is <1 or >2)
                throw BadFormat();
            // Scanning guarantees accurate EOF/loop points, including files without Xing/VBRI.
            if(mpg123_scan(_handle)!=Ok)throw BadFormat();
            long total=mpg123_length(_handle);
            if(total is <=0 or >int.MaxValue)throw BadFormat();
            rate=(int)nativeRate;frames=(int)total;
        }
        catch(DllNotFoundException error)
        {
            var failure=new NotSupportedException("MP3 playback needs the optional system libmpg123.so.0",error);
            ResourceCleanup.Dispose(this,failure);
            throw failure;
        }
        catch(Exception error){ResourceCleanup.Dispose(this,error);throw;}
    }
    private static InvalidDataException BadFormat()=>new("invalid or unsupported MPEG audio stream");
    public int Read(float* samples,int channels,int frames)
    {
        int stride=channels*sizeof(float);
        int result=mpg123_read(_handle,samples,(nuint)(frames*stride),out nuint bytes);
        if(result is not (Ok or Done)||bytes%(nuint)stride!=0)throw BadFormat();
        return (int)(bytes/(nuint)stride);
    }
    public void Seek(int frame)
    {if(mpg123_seek(_handle,frame,0)!=frame)throw new InvalidDataException("MP3 seek failed");}
    public void Dispose()
    {
        if(_handle!=0){mpg123_delete(_handle);_handle=0;}
        if(_self.IsAllocated)_self.Free();
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static nint ReadInput(nint opaque,void* output,nuint request)
    {
        var self=(Mp3Decoder)GCHandle.FromIntPtr(opaque).Target!;
        int length=(int)Math.Min(request,(nuint)(self._data.Length-self._cursor));
        self._data.AsSpan(self._cursor,length).CopyTo(new Span<byte>(output,length));
        self._cursor+=length;return length;
    }
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static long SeekInput(nint opaque,long offset,int origin)
    {
        var self=(Mp3Decoder)GCHandle.FromIntPtr(opaque).Target!;
        long start=origin switch{0=>0,1=>self._cursor,2=>self._data.Length,_=>-1};
        if(start<0||offset<-start||offset>self._data.Length-start)return -1;
        return self._cursor=(int)(start+offset);
    }
    [LibraryImport(Library)] private static partial int mpg123_init();
    [LibraryImport(Library)] private static partial nint mpg123_new(nint decoder,out int error);
    [LibraryImport(Library)] private static partial void mpg123_delete(nint handle);
    [LibraryImport(Library)] private static partial int mpg123_format_none(nint handle);
    [LibraryImport(Library)] private static partial void mpg123_rates(out long* rates,out nuint count);
    [LibraryImport(Library)] private static partial int mpg123_format(nint handle,long rate,int channels,int encoding);
    [LibraryImport(Library)] private static partial int mpg123_replace_reader_handle(nint handle,
        delegate* unmanaged[Cdecl]<nint,void*,nuint,nint> read,
        delegate* unmanaged[Cdecl]<nint,long,int,long> seek,nint cleanup);
    [LibraryImport(Library)] private static partial int mpg123_open_handle(nint handle,nint opaque);
    [LibraryImport(Library)] private static partial int mpg123_getformat(nint handle,out long rate,out int channels,out int encoding);
    [LibraryImport(Library)] private static partial int mpg123_scan(nint handle);
    [LibraryImport(Library)] private static partial long mpg123_length(nint handle);
    [LibraryImport(Library)] private static partial long mpg123_seek(nint handle,long frame,int origin);
    [LibraryImport(Library)] private static partial int mpg123_read(nint handle,float* output,nuint size,out nuint outputSize);
}
#endif
