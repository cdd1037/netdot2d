namespace Godot;

public class TextureProgressBar:Range
{
    public enum FillModeEnum
    {
        LeftToRight,RightToLeft,TopToBottom,BottomToTop,Clockwise,CounterClockwise,
        BilinearLeftAndRight,BilinearTopAndBottom,ClockwiseAndCounterClockwise
    }
    private Texture2D? _under,_progress,_over;
    private Color _tintUnder=Colors.White,_tintProgress=Colors.White,_tintOver=Colors.White;
    private Vector2 _offset;
    private int _fill;
    public Texture2D? TextureUnder {get=>_under;set=>SetTexture(ref _under,value);}
    public Texture2D? TextureProgress {get=>_progress;set=>SetTexture(ref _progress,value);}
    public Texture2D? TextureOver {get=>_over;set=>SetTexture(ref _over,value);}
    public Color TintUnder {get=>_tintUnder;set{_tintUnder=value;QueueRedraw();}}
    public Color TintProgress {get=>_tintProgress;set{_tintProgress=value;QueueRedraw();}}
    public Color TintOver {get=>_tintOver;set{_tintOver=value;QueueRedraw();}}
    public Vector2 TextureProgressOffset {get=>_offset;set{_offset=value;QueueRedraw();}}
    public int FillMode
    {
        get=>_fill;
        set
        {
            if(value is not (0 or 1 or 2 or 3 or 6 or 7))throw new NotSupportedException("radial TextureProgressBar");
            if(_fill!=value){_fill=value;QueueRedraw();}
        }
    }
    public TextureProgressBar()=>MouseFilter=MouseFilterEnum.Pass;
    private void SetTexture(ref Texture2D? slot,Texture2D? texture)
    {
        if(ReferenceEquals(slot,texture))return;
        slot=texture;InvalidateLayout();QueueRedraw();
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            Vector2 size=Vector2.One;
            Add(_under);Add(_progress);Add(_over);
            return size;
            void Add(Texture2D? texture)
            {
                if(texture is not null)size=new(MathF.Max(size.X,texture.GetWidth()),MathF.Max(size.Y,texture.GetHeight()));
            }
        }
    }
    protected override void OnValueStored()=>QueueRedraw();
    internal override void DrawBuiltIn()
    {
        if(_under is {} background)DrawTexture(background,Vector2.Zero,_tintUnder);
        float ratio=(float)Ratio;
        if(_progress is {} fill&&ratio>0)
        {
            var size=fill.GetSize();
            bool vertical=_fill is 2 or 3 or 7;
            var clipped=vertical?new Vector2(size.X,size.Y*ratio):new Vector2(size.X*ratio,size.Y);
            var start=(size-clipped)*(_fill is 1 or 3?1:_fill is 6 or 7?.5f:0);
            DrawTextureRectRegion(fill,new(start+_offset,clipped),new(start,clipped),_tintProgress);
        }
        if(_over is {} overlay)DrawTexture(overlay,Vector2.Zero,_tintOver);
    }
}
