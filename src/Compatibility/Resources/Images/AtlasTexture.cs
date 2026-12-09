namespace Godot;

public sealed class AtlasTexture:Texture2D
{
    public AtlasTexture():base("",0,0){}
    private Texture2D? _atlas;
    public Texture2D? Atlas
    {
        get=>_atlas;
        set
        {
            for(Texture2D? p=value;p is AtlasTexture a;p=a.Atlas)
                if(ReferenceEquals(p,this))throw new ArgumentException("cyclic atlas");
            _atlas=value;
        }
    }
    public Rect2 Region {get;set;}
    public Rect2 Margin {get;set;}
    public bool FilterClip {get;set;}
    private float RegionWidth=>MathF.Floor(Region.Size.X);
    private float RegionHeight=>MathF.Floor(Region.Size.Y);
    public override int GetWidth()=>RegionWidth==0?Atlas?.GetWidth()??1:(int)(RegionWidth+Margin.Size.X);
    public override int GetHeight()=>RegionHeight==0?Atlas?.GetHeight()??1:(int)(RegionHeight+Margin.Size.Y);
    public override Image.Format GetFormat()=>Atlas?.GetFormat()??Image.Format.Rgba8;
    public override Image? GetImage()
    {
        if(Disposed||Atlas is not {} atlas)return null;
        using var image=atlas.GetImage();
        if(image is null)return null;
        // Readback crops atlas pixels; the margin only affects drawing and logical size.
        var region=PixelRegion(atlas);
        return image.GetRegion(new((int)region.Position.X,(int)region.Position.Y,
            (int)region.Size.X,(int)region.Size.Y));
    }
    public override void Dispose(){base.Dispose();Atlas=null;}
    internal Rect2 PixelRegion(Texture2D atlas)=>new(Region.Position,new(RegionWidth==0?atlas.GetWidth():RegionWidth,
        RegionHeight==0?atlas.GetHeight():RegionHeight));
}

public static class TextureRegions
{
    public static bool Resolve(Texture2D texture,Rect2 destination,Rect2? source,bool clip,
        out Texture2D image,out Rect2 dest,out Rect2? region,out bool filterClip)
    {
        image=texture;dest=destination;region=source;filterClip=clip&&source is not null;
        if(!destination.HasArea())return false;
        if(texture is not AtlasTexture atlas)
        {
            if(source is { } crop)
            {
                if(!ClipRect(destination,crop,new Rect2(0,0,texture.GetWidth(),texture.GetHeight()),out dest,out var clipped))return false;
                region=clipped;
            }
            return true;
        }
        if(atlas.Atlas is not { } sheet)return false;
        var atlasRegion=atlas.PixelRegion(sheet);
        var local=source??new Rect2(Vector2.Zero,atlas.GetSize());
        var absolute=new Rect2(local.Position+atlasRegion.Position-atlas.Margin.Position,local.Size);
        if(!ClipRect(destination,absolute,atlasRegion,out var insideDest,out var inside))return false;
        return Resolve(sheet,insideDest,inside,atlas.FilterClip,out image,out dest,out region,out filterClip);
    }
    private static bool ClipRect(Rect2 dest,Rect2 source,Rect2 limit,out Rect2 outDest,out Rect2 clipped)
    {
        outDest=dest;clipped=default;
        if(!source.HasArea())return false;
        Vector2 begin=new(MathF.Max(source.Position.X,limit.Position.X),MathF.Max(source.Position.Y,limit.Position.Y));
        Vector2 end=new(MathF.Min(source.End.X,limit.End.X),MathF.Min(source.End.Y,limit.End.Y));
        clipped=new(begin,end-begin);
        if(!clipped.HasArea())return false;
        var x=dest.Size.X/source.Size.X;var y=dest.Size.Y/source.Size.Y;
        var offset=begin-source.Position;
        outDest=new(dest.Position+new Vector2(offset.X*x,offset.Y*y),new(clipped.Size.X*x,clipped.Size.Y*y));
        return true;
    }
}
