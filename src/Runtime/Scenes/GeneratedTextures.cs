using Godot;

namespace NetDot2D.Runtime;
internal sealed unsafe partial class Assets
{
    private readonly Dictionary<ImageTexture,(nint Handle,long Revision)> _generated=new(ReferenceEqualityComparer.Instance);
    private nint GetGenerated(ImageTexture image)
    {
        ObjectDisposedException.ThrowIf(image.Disposed,image);
        if(_generated.TryGetValue(image,out var cached)&&cached.Revision==image.Revision)return cached.Handle;
        nint texture=CreateTexture(image.GetWidth(),image.GetHeight(),image.Pixels);
        if(cached.Handle==0)image.Released+=RemoveGenerated;
        else Gpu.s2_free_texture(host,cached.Handle);
        _generated[image]=(texture,image.Revision);
        return texture;
    }
    private void RemoveGenerated(ImageTexture image)
    {
        if(!_generated.Remove(image,out var cached))return;
        image.Released-=RemoveGenerated;
        Gpu.s2_free_texture(host,cached.Handle);
    }
    private void ClearGenerated()
    {
        foreach(var (image,cached) in _generated)
        {
            image.Released-=RemoveGenerated;
            Gpu.s2_free_texture(host,cached.Handle);
        }
        _generated.Clear();
    }
}
