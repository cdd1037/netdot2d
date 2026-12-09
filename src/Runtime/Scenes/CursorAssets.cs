using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;
internal sealed unsafe partial class Assets
{
    public byte[] CursorPixels(Texture2D texture)
    {
        var extent=new Rect2(0,0,texture.GetWidth(),texture.GetHeight());
        if(!TextureRegions.Resolve(texture,extent,null,false,out var image,out var dest,out var source,out _))
            throw new InvalidDataException("empty cursor source");
        int width=image.GetWidth(),height=image.GetHeight();
        Rect2 region=source??new(0,0,width,height);
        if(!Integral(region)||!Integral(dest)||region.Size!=dest.Size||
            !region.HasArea()||!dest.HasArea()||!new Rect2(0,0,width,height).Encloses(region)||!extent.Encloses(dest))
            throw new InvalidDataException("native cursor requires integer atlas bounds");
        ObjectDisposedException.ThrowIf(image.Disposed,image);
        ReadOnlySpan<byte> packed=image switch
        {
            ImageTexture generated=>generated.Pixels,
            PackedTexture asset=>asset.ReadPixels(),
            _ when PackTexture.IsKey(image.Asset)=>ReadPackedCursor(image),
            _=>throw new InvalidDataException("invalid cursor asset key"),
        };
        if(packed.Length!=checked(4*width*height))throw new InvalidDataException("invalid cursor pixel buffer");
        int stride=(int)extent.Size.X*4;
        byte[] rgba=new byte[(int)extent.Size.Y*stride];
        for(int y=0;y<(int)region.Size.Y;y++)
            packed.Slice(((y+(int)region.Position.Y)*width+(int)region.Position.X)*4,(int)region.Size.X*4)
                .CopyTo(rgba.AsSpan((y+(int)dest.Position.Y)*stride+(int)dest.Position.X*4));
        return rgba;
    }
    private byte[] ReadPackedCursor(Texture2D image)
    {
        if(_textures.TryGetValue(image.Asset,out var loaded)||_overlayTextureFiles.ContainsKey(image.Asset))
        {
            var packed=loaded.Texture??(PackedTexture)Load(image.Asset)!;
            if(packed.GetSize()!=image.GetSize())throw new InvalidDataException("cursor texture does not match packed dimensions");
            return packed.ReadPixels();
        }
        return ReadTextureSnapshot(image,Path.Combine(directory,"textures",image.Asset));
    }
    private static bool Integral(Rect2 r)=>r.Position==r.Position.Floor()&&r.Size==r.Size.Floor();
}
