using System.Security.Cryptography;
using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class Assets
{
    private readonly Dictionary<string,ResidentTexture> _textures=new(StringComparer.Ordinal);
    private readonly Dictionary<string,WeakReference<PackedTexture>> _namedTextures=new(StringComparer.Ordinal);

    public Texture2D? LoadNamed(IReadOnlyDictionary<string,string>? index,string path)
    {
        if(!TryFindNamed(path,index,_overlayTextureNames,out var key))return null;
        if(_namedTextures.TryGetValue(path,out var cached)&&cached.TryGetTarget(out var named)&&
            !named.Disposed&&named.ResourcePath==path)return named;
        named=new(this,key,AcquireTexture(key),path);
        if(cached is null)_namedTextures.Add(path,new(named));
        else cached.SetTarget(named);
        return named;
    }
    public Texture2D? Load(string? key)
    {
        if(key is null)return null;
        var lease=AcquireTexture(key);
        if(lease.Anonymous is not {Disposed:false} texture)
            lease.Anonymous=texture=new(this,key,lease);
        return texture;
    }

    private TextureLease AcquireTexture(string key)
    {
        ObjectDisposedException.ThrowIf(_disposed,this);
        if(!PackTexture.IsKey(key))throw new InvalidDataException("invalid texture key");
        if(!_textures.TryGetValue(key,out var entry))
        {
            bool overlay=_overlayTextureFiles.TryGetValue(key,out var file);
            using var source=overlay?File.OpenRead(file!):files.Open("textures/"+key);
            var data=ReadTextureData(source,out int w,out int h);
            if(overlay)CheckOverlayPixels(key,w,h,data);
            _textures.Add(key,entry=new(CreateTexture(w,h,data),w,h,overlay));
        }
        // If the old lease died but no sweep has run, the existing upload is still usable.
        if(!entry.Lease.TryGetTarget(out var lease))entry.Lease.SetTarget(lease=new(entry));
        return lease;
    }

    private static void CheckOverlayPixels(string key,int width,int height,ReadOnlySpan<byte> pixels)
    {
        // An overlay can be edited after it was mounted. Never upload different pixels under
        // an existing content key when we reload an evicted texture.
        Span<byte> header=stackalloc byte[PackTexture.HeaderSize];
        PackTexture.WriteHeader(header,width,height);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(header);hash.AppendData(pixels);
        if(!Convert.ToHexString(hash.GetHashAndReset()).Equals(key[..64],StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("overlay texture no longer matches its content hash");
    }

    // The cache owns the native handle, not its lease. All named/unnamed resource
    // wrappers for a content key keep the same lease alive.
    private sealed record ResidentTexture(nint Handle,int Width,int Height,bool Overlay)
    {
        public readonly WeakReference<TextureLease> Lease=new(null!);
    }

    private sealed class TextureLease(ResidentTexture resident)
    {
        public readonly ResidentTexture Resident=resident;
        public PackedTexture? Anonymous;
    }

    private void CollectUnusedPackedTextures()
    {
        // Only the render thread changes these maps, at a submitted-frame boundary.
        // SDL defers the actual GPU destruction until all in-flight uses are finished.
        foreach(var (key,entry) in _textures)
            if(!entry.Lease.TryGetTarget(out _))
            {
                ReleaseTexture(entry.Handle);
                _textures.Remove(key);
            }
        foreach(var (path,reference) in _namedTextures)
            if(!reference.TryGetTarget(out var texture)||texture.Disposed)_namedTextures.Remove(path);
    }

    private static byte[] ReadTextureData(Stream file,out int width,out int height)
    {
        byte[] data = GC.AllocateUninitializedArray<byte>(PackTexture.ReadHeader(file, out width, out height));
        file.ReadExactly(data);
        return data;
    }
    private byte[] ReadTextureSnapshot(Texture2D texture)
    {
        using var file=files.Open("textures/"+texture.Asset);
        var rgba=ReadTextureData(file,out int width,out int height);
        if(width!=texture.GetWidth()||height!=texture.GetHeight())
            throw new InvalidDataException("packed texture changed dimensions");
        return rgba;
    }

    // Base pack bytes are immutable. MOD pixels can change on disk, so read
    // those from the uploaded texture on demand instead of keeping a CPU copy.
    private sealed class PackedTexture(Assets owner,string key,TextureLease lease,string resourcePath=""):
        Texture2D(key,lease.Resident.Width,lease.Resident.Height,resourcePath)
    {
        private TextureLease? _lease=lease;
        private ResidentTexture Resident=>_lease?.Resident??throw new ObjectDisposedException(nameof(PackedTexture));
        public nint HandleFor(Assets assets)=>owner==assets?Resident.Handle:assets.AcquireTexture(Asset).Resident.Handle;
        public byte[] ReadPixels()=>Resident.Overlay?owner.DownloadTexture(Resident):owner.ReadTextureSnapshot(this);
        public override Image? GetImage()
        {
            if(Disposed||Resident.Overlay&&owner._disposed)return null;
            return Image.TakeRgba(GetWidth(), GetHeight(), ReadPixels());
        }
        public override void Dispose()
        {
            base.Dispose();
            _lease=null;
        }
    }

    private byte[] DownloadTexture(ResidentTexture texture)=>DownloadPixels(texture.Handle,texture.Width,texture.Height);

    private void ClearPackedTextures()
    {
        foreach(var entry in _textures.Values)ReleaseTexture(entry.Handle);
        _textures.Clear();
        _namedTextures.Clear();
    }
}
