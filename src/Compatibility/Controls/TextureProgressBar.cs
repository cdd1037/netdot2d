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
    private float _radialAngle,_radialDegrees=360;
    private Vector2 _radialOffset;
    public float RadialInitialAngle
    {
        get=>_radialAngle;
        set
        {
            if(!float.IsFinite(value))throw new ArgumentOutOfRangeException(nameof(value));
            _radialAngle=value<0||value>360?(value%360+360)%360:value;
            QueueRedraw();
        }
    }
    public float RadialFillDegrees
    {
        get=>_radialDegrees;
        set
        {
            if(float.IsNaN(value))throw new ArgumentOutOfRangeException(nameof(value));
            _radialDegrees=Math.Clamp(value,0,360);
            QueueRedraw();
        }
    }
    public Vector2 RadialCenterOffset {get=>_radialOffset;set{_radialOffset=value;QueueRedraw();}}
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
            if(value is <0 or >8)throw new ArgumentOutOfRangeException(nameof(value));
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
            if(_fill is 4 or 5 or 8)DrawRadial(fill,size,ratio);
            else
            {
                bool vertical=_fill is 2 or 3 or 7;
                var clipped=vertical?new Vector2(size.X,size.Y*ratio):new Vector2(size.X*ratio,size.Y);
                var start=(size-clipped)*(_fill is 1 or 3?1:_fill is 6 or 7?.5f:0);
                DrawTextureRectRegion(fill,new(start+_offset,clipped),new(start,clipped),_tintProgress);
            }
        }
        if(_over is {} overlay)DrawTexture(overlay,Vector2.Zero,_tintOver);
    }
    private void DrawRadial(Texture2D texture,Vector2 size,float ratio)
    {
        if(size.X<=0||size.Y<=0)return;
        float turns=ratio*_radialDegrees/360;
        if(turns<=0)return;
        if(turns>=1){DrawTexture(texture,_offset,_tintProgress);return;}
        var center=new Vector2(
            Math.Clamp(.5f+_radialOffset.X/size.X,0,1),
            Math.Clamp(.5f+_radialOffset.Y/size.Y,0,1));
        float initial=_radialAngle/360;
        float start=initial-(_fill==5?turns:_fill==8?turns*.5f:0);
        float end=start+turns;
        // Angular fractions meet at the rectangle's diagonal rays. Split the
        // sweep at those rays so each fan triangle follows a texture edge.
        List<Vector2> points=[center,Edge(start)];
        for(float corner=MathF.Floor(start*4+.5f)*.25f+.125f;corner<end;corner+=.25f)
            Add(Edge(corner));
        Add(Edge(end));
        if(points.Count>=3)DrawMaskedTexture(texture,new(_offset,size),_tintProgress,points.ToArray());

        void Add(Vector2 vertex)
        {
            if(!points.Skip(1).Contains(vertex))points.Add(vertex);
        }
        Vector2 Edge(float turn)
        {
            float angle=turn*MathF.Tau;
            var dir=new Vector2(MathF.Sin(angle),-MathF.Cos(angle));
            float x=dir.X<0?center.X:1-center.X,y=dir.Y<0?center.Y:1-center.Y;
            float limit=MathF.Max(.5f,MathF.Max(x>0?MathF.Abs(dir.X):0,y>0?MathF.Abs(dir.Y):0));
            return center+new Vector2(x*dir.X,y*dir.Y)/limit;
        }
    }

}
