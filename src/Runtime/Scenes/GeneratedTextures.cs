using System.Collections.Concurrent;
using Godot;

namespace NetDot2D.Runtime;
internal sealed unsafe partial class Assets
{
    // Instance IDs never keep resources alive. The renderer owns GPU handles until
    // the managed texture is disposed or becomes unreachable.
    private readonly Dictionary<ulong,GeneratedTexture> _generated=[];
    private readonly ConcurrentQueue<ulong> _releasedGenerated=new();
    private readonly int _renderThread=Environment.CurrentManagedThreadId;
    private Func<ImageTexture,byte[]?>? _generatedReadback;

    private sealed class GeneratedTexture(ImageTexture image,nint handle)
    {
        public readonly WeakReference<ImageTexture> Source=new(image);
        public nint Handle=handle;
        public long Revision=image.Revision;
        public long AllocationRevision=image.AllocationRevision;
    }

    private nint GetGenerated(ImageTexture image)
    {
        ObjectDisposedException.ThrowIf(image.Disposed,image);
        ulong id=image.GetInstanceId();
        if(_generated.TryGetValue(id,out var cached))
        {
            if(cached.AllocationRevision!=image.AllocationRevision)
            {
                // SetImage replaces the backing texture, including when its size did not
                // change. Draws already queued still reference the previous allocation.
                BeforeTextureChange?.Invoke(cached.Handle);
                nint replacement=CreateTexture(image.GetWidth(),image.GetHeight(),UploadPixels(image));
                Gpu.s2_free_texture(host,cached.Handle);
                cached.Handle=replacement;
                cached.AllocationRevision=image.AllocationRevision;
                cached.Revision=image.Revision;
                Uploaded(image);
            }
            else if(cached.Revision!=image.Revision)
            {
                // Record pending draws before the upload can cycle their texture.
                BeforeTextureChange?.Invoke(cached.Handle);
                fixed(byte* pixels=UploadPixels(image))
                    if(Gpu.s2_update_texture(host,cached.Handle,image.GetWidth(),image.GetHeight(),pixels)==0)
                        throw Gpu.Fail("update texture");
                cached.Revision=image.Revision;
                Uploaded(image);
            }
            return cached.Handle;
        }
        nint texture=CreateTexture(image.GetWidth(),image.GetHeight(),UploadPixels(image));
        _generated.Add(id,new(image,texture));
        image.Released+=QueueGeneratedRelease;
        if(image.Disposed)QueueGeneratedRelease(image);
        Uploaded(image);
        return texture;
    }

    private static ReadOnlySpan<byte> UploadPixels(ImageTexture image)
    {
        var pixels=image.PendingPixels;
        if(pixels.IsEmpty)pixels=image.Pixels;
        if(pixels.IsEmpty)throw new InvalidOperationException("ImageTexture has no pixels to upload. Use SetImage to initialize it.");
        return pixels;
    }

    private void Uploaded(ImageTexture image)=>image.MarkUploaded(_generatedReadback??=ReadGeneratedPixels);

    private byte[]? ReadGeneratedPixels(ImageTexture image)
    {
        if(Environment.CurrentManagedThreadId!=_renderThread)
            throw new InvalidOperationException("GPU texture readback must run on the render thread.");
        if(_disposed||!_generated.TryGetValue(image.GetInstanceId(),out var entry))return null;
        return DownloadPixels(entry.Handle,image.GetWidth(),image.GetHeight());
    }

    // Dispose may run on a non-render thread. Only queue an ID here.
    private void QueueGeneratedRelease(ImageTexture image)=>_releasedGenerated.Enqueue(image.GetInstanceId());

    private void DrainGeneratedReleases()
    {
        while(_releasedGenerated.TryDequeue(out ulong id))
            if(_generated.TryGetValue(id,out var entry))RemoveGenerated(id,entry);
    }

    private void CollectUnusedGeneratedTextures()
    {
        foreach(var (id,cached) in _generated)
            if(!cached.Source.TryGetTarget(out var image)||image.Disposed)RemoveGenerated(id,cached);
    }

    private void RemoveGenerated(ulong id,GeneratedTexture cached)
    {
        if(cached.Source.TryGetTarget(out var image))
        {
            image.Released-=QueueGeneratedRelease;
            image.ForgetReadback(_generatedReadback);
        }
        ReleaseTexture(cached.Handle);
        _generated.Remove(id);
    }

    private void ClearGenerated()
    {
        foreach(var (id,cached) in _generated)RemoveGenerated(id,cached);
        _releasedGenerated.Clear();
    }
}
