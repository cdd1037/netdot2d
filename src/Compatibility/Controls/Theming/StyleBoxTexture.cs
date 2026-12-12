namespace Godot;

public class StyleBoxTexture:StyleBox
{
    public enum AxisStretchMode { Stretch,Tile,TileFit }
    private readonly float[] _margins=new float[4],_expand=new float[4];
    public Texture2D? Texture {get;set;}
    public Rect2 RegionRect {get;set;}
    public bool DrawCenter {get;set;}=true;
    public Color ModulateColor {get;set;}=Colors.White;
    public AxisStretchMode AxisStretchHorizontal {get;set;}
    public AxisStretchMode AxisStretchVertical {get;set;}
    public float TextureMarginLeft {get=>_margins[0];set=>SetTextureMargin(Side.Left,value);}
    public float TextureMarginTop {get=>_margins[1];set=>SetTextureMargin(Side.Top,value);}
    public float TextureMarginRight {get=>_margins[2];set=>SetTextureMargin(Side.Right,value);}
    public float TextureMarginBottom {get=>_margins[3];set=>SetTextureMargin(Side.Bottom,value);}
    public float ExpandMarginLeft {get=>_expand[0];set=>SetExpandMargin(Side.Left,value);}
    public float ExpandMarginTop {get=>_expand[1];set=>SetExpandMargin(Side.Top,value);}
    public float ExpandMarginRight {get=>_expand[2];set=>SetExpandMargin(Side.Right,value);}
    public float ExpandMarginBottom {get=>_expand[3];set=>SetExpandMargin(Side.Bottom,value);}
    public float GetTextureMargin(Side side)=>_margins[(int)side];
    public float GetExpandMargin(Side side)=>_expand[(int)side];
    public void SetTextureMargin(Side side,float size)
    {
        if(!float.IsFinite(size)||size<0)throw new ArgumentOutOfRangeException(nameof(size));
        if(_margins[(int)side]!=size){_margins[(int)side]=size;Control.InvalidateSharedLayout();}
    }
    public void SetExpandMargin(Side side,float size)
    {
        if(!float.IsFinite(size))throw new ArgumentOutOfRangeException(nameof(size));
        _expand[(int)side]=size;
    }
    public void SetTextureMarginAll(float size)
    {
        for(int i=0;i<4;i++)SetTextureMargin((Side)i,size);
    }
    public void SetExpandMarginAll(float size)
    {
        for(int i=0;i<4;i++)SetExpandMargin((Side)i,size);
    }
    protected override float StyleMargin(Side side)=>GetTextureMargin(side);
    public Rect2 GetDrawRect(Rect2 rect)=>new(rect.Position-new Vector2(_expand[0],_expand[1]),
        rect.Size+new Vector2(_expand[0]+_expand[2],_expand[1]+_expand[3]));

    private const int MaxSlices=16384;
    private readonly record struct Part(float Offset,float Length,float SourceOffset,float SourceLength,bool Center);
    private readonly record struct Geometry(Texture2D Image,Rect2 Target,Rect2 Source,float Left,float Top,float Right,float Bottom,
        AxisStretchMode H,AxisStretchMode V,bool Fill);
    public readonly record struct Slice(Rect2 Target,Rect2 Source);
    private Geometry? _cachedGeometry;
    private Slice[] _cached=[];
    public readonly record struct NinePatch(Texture2D Texture,Rect2 Target,Rect2 Source,Vector4 Insets,bool DrawCenter,
        AxisStretchMode Horizontal,AxisStretchMode Vertical)
    {
        public IReadOnlyList<Slice> GetSlices()=>BuildSlices(new(Texture,Target,Source,Insets.X,Insets.Y,Insets.Z,Insets.W,
            Horizontal,Vertical,DrawCenter));
    }
    internal NinePatch? GetNinePatch(Rect2 rect)
    {
        if(ResolveGeometry(rect) is not {} g||g.Left+g.Right>=g.Source.Size.X||g.Top+g.Bottom>=g.Source.Size.Y||
            g.H is <AxisStretchMode.Stretch or >AxisStretchMode.TileFit||g.V is <AxisStretchMode.Stretch or >AxisStretchMode.TileFit)
            return null;
        return new(g.Image,g.Target,g.Source,new(g.Left,g.Top,g.Right,g.Bottom),g.Fill,g.H,g.V);
    }
    private Geometry? ResolveGeometry(Rect2 rect)
    {
        if(Texture is not {} view ||
            !TextureRegions.Resolve(view,rect,RegionRect.HasArea()?RegionRect:null,false,out var image,out var target,out var crop,out _))
            return null;
        var source=crop??new Rect2(Vector2.Zero,image.GetSize());
        target=GetDrawRect(target);
        return target.HasArea()?new Geometry(image,target,source,TextureMarginLeft,TextureMarginTop,TextureMarginRight,TextureMarginBottom,
            AxisStretchHorizontal,AxisStretchVertical,DrawCenter):null;
    }
    public (Texture2D? Image,IReadOnlyList<Slice> Regions) SliceRegions(Rect2 rect)
    {
        if(ResolveGeometry(rect) is not {} key)return (null,Array.Empty<Slice>());
        if(_cachedGeometry==key)return (key.Image,_cached);
        _cached=BuildSlices(key);_cachedGeometry=key;
        return (key.Image,_cached);
    }
    private static Slice[] BuildSlices(Geometry key)
    {
        var (target,source)=(key.Target,key.Source);
        var horiz=Axis(target.Size.X,source.Size.X,key.Left,key.Right,key.H);
        var vert=Axis(target.Size.Y,source.Size.Y,key.Top,key.Bottom,key.V);
        if((long)horiz.Count*vert.Count>MaxSlices)throw new InvalidOperationException("Nine-slice style box exceeds the tile budget");
        var slices=new List<Slice>(horiz.Count*vert.Count);
        foreach(var y in vert)
        foreach(var x in horiz)
        {
            if(!key.Fill&&x.Center&&y.Center)continue;
            slices.Add(new(new(target.Position+new Vector2(x.Offset,y.Offset),new(x.Length,y.Length)),
                new(source.Position+new Vector2(x.SourceOffset,y.SourceOffset),new(x.SourceLength,y.SourceLength))));
        }
        return slices.ToArray();
    }
    private static List<Part> Axis(float size,float tex,float start,float end,AxisStretchMode stretch)
    {
        List<Part> result=[];
        start=Math.Clamp(start,0,tex);end=Math.Clamp(end,0,tex);
        float a=Math.Min(start,size),b=Math.Max(a,size-end);
        if(a>0)result.Add(new(0,a,0,a,false));
        float center=b-a,pattern=tex-start-end;
        if(center>0)
        {
            if(pattern<=0)
            {
                // With touching source corners the center samples their shared edge.
                float sample=Math.Clamp(start-.5f,0,Math.Max(0,tex-1));
                result.Add(new(a,center,sample,Math.Min(1,tex),true));
            }
            else
            {
                float count=stretch switch
                {
                    AxisStretchMode.Stretch=>1,
                    AxisStretchMode.Tile=>MathF.Ceiling(center/pattern),
                    AxisStretchMode.TileFit=>MathF.Max(1,MathF.Floor(center/pattern+.5f)),
                    _=>throw new ArgumentOutOfRangeException(nameof(stretch))
                };
                if(!float.IsFinite(count)||count>MaxSlices)throw new InvalidOperationException("Nine-slice axis exceeds the tile budget");
                float tile=stretch==AxisStretchMode.Tile?pattern:center/count;
                for(int i=0;i<(int)count;i++)
                {
                    float p=i*tile,len=Math.Min(tile,center-p);
                    if(len>0)result.Add(new(a+p,len,start,pattern*(len/tile),true));
                }
            }
        }
        if(size>b)result.Add(new(b,size-b,tex-(size-b),size-b,false));
        return result;
    }
}
