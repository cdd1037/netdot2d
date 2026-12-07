using Godot;

namespace Slim2D.Runner;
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
        ReadOnlySpan<byte> packed;
        if(image is ImageTexture generated)
        {
            ObjectDisposedException.ThrowIf(generated.Disposed,generated);
            packed=generated.Pixels;
        }
        else
        {
            if(image.Asset.Length!=69||!image.Asset.EndsWith(".rgba",StringComparison.Ordinal)||!IsHex(image.Asset.AsSpan(0,64)))
                throw new InvalidDataException("invalid cursor asset key");
            byte[] stored=File.ReadAllBytes(Path.Combine(directory,"textures",image.Asset));
            if(stored.Length<8)throw new InvalidDataException("invalid cursor asset");
            packed=stored.AsSpan(8);
        }
        if(packed.Length!=checked(4*width*height))throw new InvalidDataException("invalid cursor pixel buffer");
        int stride=(int)extent.Size.X*4;
        byte[] rgba=new byte[(int)extent.Size.Y*stride];
        for(int y=0;y<(int)region.Size.Y;y++)
            packed.Slice(((y+(int)region.Position.Y)*width+(int)region.Position.X)*4,(int)region.Size.X*4)
                .CopyTo(rgba.AsSpan((y+(int)dest.Position.Y)*stride+(int)dest.Position.X*4));
        return rgba;
    }
    private static bool Integral(Rect2 r)=>r.Position==r.Position.Floor()&&r.Size==r.Size.Floor();
}
