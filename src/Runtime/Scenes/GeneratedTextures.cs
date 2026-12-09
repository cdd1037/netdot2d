using Godot;

namespace NetDot2D.Runtime;
internal sealed unsafe partial class Assets
{
    private readonly Dictionary<ImageTexture,(nint Handle,long Revision)> _generated=new(ReferenceEqualityComparer.Instance);
    private nint GetGenerated(ImageTexture image)
    {
        ObjectDisposedException.ThrowIf(image.Disposed,image);
        if(_generated.TryGetValue(image,out var cached))
        {
            if(cached.Revision!=image.Revision)
            {
                // Record pending draws before the upload can cycle their texture.
                BeforeTextureChange?.Invoke(cached.Handle);
                fixed(byte* pixels=image.Pixels)
                    if(Gpu.s2_update_texture(host,cached.Handle,image.GetWidth(),image.GetHeight(),pixels)==0)
                        throw Gpu.Fail("update texture");
                _generated[image]=(cached.Handle,image.Revision);
            }
            return cached.Handle;
        }
        nint texture=CreateTexture(image.GetWidth(),image.GetHeight(),image.Pixels);
        image.Released+=RemoveGenerated;
        _generated.Add(image,(texture,image.Revision));
        return texture;
    }
    private void RemoveGenerated(ImageTexture image)
    {
        if(!_generated.Remove(image,out var cached))return;
        image.Released-=RemoveGenerated;
        ReleaseTexture(cached.Handle);
    }
    private void ClearGenerated()
    {
        foreach(var (image,cached) in _generated)
        {
            image.Released-=RemoveGenerated;
            ReleaseTexture(cached.Handle);
        }
        _generated.Clear();
    }
}
