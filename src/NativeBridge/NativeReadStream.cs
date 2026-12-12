using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NetDot2D.Native;

// The decoder borrows this handle. Close the decoder before disposing the managed source.
internal sealed unsafe class NativeReadStream : IDisposable
{
    private readonly Stream _source;
    private GCHandle _handle;

    internal NativeReadStream(Stream source)
    {
        _source = source;
        try
        {
            if (!source.CanRead || !source.CanSeek) throw new InvalidDataException("The native reader needs a seekable resource.");
            Length = source.Length;
            _handle = GCHandle.Alloc(this);
        }
        catch { source.Dispose(); throw; }
    }

    internal long Length { get; }
    internal nint Context => GCHandle.ToIntPtr(_handle);
    internal static delegate* unmanaged[Cdecl]<nint, long, byte*, int, int> Callback => &ReadAt;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int ReadAt(nint context, long offset, byte* buffer, int count)
    {
        try
        {
            var reader = (NativeReadStream)GCHandle.FromIntPtr(context).Target!;
            if (offset < 0 || offset > reader.Length || count < 0 || count > reader.Length - offset)
                return -1;
            if (reader._source.Position != offset) reader._source.Position = offset;
            return reader._source.ReadAtLeast(new Span<byte>(buffer, count), count, false);
        }
        catch (Exception) { return -1; } // Never unwind a managed exception across the native ABI.
    }

    public void Dispose()
    {
        if (!_handle.IsAllocated) return;
        _handle.Free();
        _source.Dispose();
    }
}
