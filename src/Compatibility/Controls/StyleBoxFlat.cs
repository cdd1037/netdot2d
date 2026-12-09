namespace Godot;

public partial class StyleBoxFlat:StyleBox
{
    private StyleBoxFlat? _canvasSnapshot;
    private void StyleChanged(){_canvasSnapshot=null;Theme.Invalidate();}
    internal StyleBoxFlat SnapshotRounded()
    {
        if(_canvasSnapshot is {} cached)return cached;
        return _canvasSnapshot=(StyleBoxFlat)MemberwiseClone();
    }
    private Color _bg=new(.18f,.18f,.18f),_border=Colors.Black;
    public Color BgColor {get=>_bg;set{if(_bg!=value){_bg=value;StyleChanged();}}}
    public Color BorderColor {get=>_border;set{if(_border!=value){_border=value;StyleChanged();}}}
    private int _borderWidthLeft;
    public int BorderWidthLeft {get=>_borderWidthLeft;set=>Change(ref _borderWidthLeft,value);}
    private int _borderWidthTop;
    public int BorderWidthTop {get=>_borderWidthTop;set=>Change(ref _borderWidthTop,value);}
    private int _borderWidthRight;
    public int BorderWidthRight {get=>_borderWidthRight;set=>Change(ref _borderWidthRight,value);}
    private int _borderWidthBottom;
    public int BorderWidthBottom {get=>_borderWidthBottom;set=>Change(ref _borderWidthBottom,value);}
    private int _cornerRadiusTopLeft;
    public int CornerRadiusTopLeft {get=>_cornerRadiusTopLeft;set=>Change(ref _cornerRadiusTopLeft,value);}
    private int _cornerRadiusTopRight;
    public int CornerRadiusTopRight {get=>_cornerRadiusTopRight;set=>Change(ref _cornerRadiusTopRight,value);}
    private int _cornerRadiusBottomRight;
    public int CornerRadiusBottomRight {get=>_cornerRadiusBottomRight;set=>Change(ref _cornerRadiusBottomRight,value);}
    private int _cornerRadiusBottomLeft;
    public int CornerRadiusBottomLeft {get=>_cornerRadiusBottomLeft;set=>Change(ref _cornerRadiusBottomLeft,value);}
    private float _expandMarginLeft;
    public float ExpandMarginLeft {get=>_expandMarginLeft;set=>Change(ref _expandMarginLeft,value);}
    private float _expandMarginTop;
    public float ExpandMarginTop {get=>_expandMarginTop;set=>Change(ref _expandMarginTop,value);}
    private float _expandMarginRight;
    public float ExpandMarginRight {get=>_expandMarginRight;set=>Change(ref _expandMarginRight,value);}
    private float _expandMarginBottom;
    public float ExpandMarginBottom {get=>_expandMarginBottom;set=>Change(ref _expandMarginBottom,value);}
    private bool _drawCenter=true;
    public bool DrawCenter {get=>_drawCenter;set=>Change(ref _drawCenter,value);}
    private bool _antiAliasing=true;
    public bool AntiAliasing {get=>_antiAliasing;set=>Change(ref _antiAliasing,value);}
    private int _cornerDetail=8;
    public int CornerDetail {get=>_cornerDetail;set=>Change(ref _cornerDetail,Math.Clamp(value,1,20));}
    private float _antiAliasingSize=1;
    public float AntiAliasingSize
    {
        get=>_antiAliasingSize;
        set{if(!float.IsFinite(value)||value<0||value>10)throw new ArgumentOutOfRangeException(nameof(value));Change(ref _antiAliasingSize,value);}
    }
    public int ShadowSize {get;set;}
    public Color ShadowColor {get;set;}=new(0,0,0,.6f);
    public Vector2 ShadowOffset {get;set;}
    private void Change<T>(ref T field,T value) where T:struct
    {
        if(EqualityComparer<T>.Default.Equals(field,value))return;
        field=value;StyleChanged();
    }
    public void SetBorderWidthAll(int width)
    {BorderWidthLeft=BorderWidthTop=BorderWidthRight=BorderWidthBottom=width;}
    public void SetCornerRadiusAll(int radius)
    {CornerRadiusTopLeft=CornerRadiusTopRight=CornerRadiusBottomRight=CornerRadiusBottomLeft=radius;}
    protected override float StyleMargin(Side side)=>Math.Max(0,side switch
    { Side.Left=>BorderWidthLeft,Side.Top=>BorderWidthTop,Side.Right=>BorderWidthRight,_=>BorderWidthBottom });

    public readonly record struct Piece(Rect2 Rect,bool Border,float Coverage=1);
    private readonly record struct Shape(Vector2 Size,int L,int T,int R,int B,int A,int C,int D,int E,float Aa);
    private Shape? _previous;
    private Piece[] _pieces=[];
    public Vector2 ExpandedOffset=>new(-ExpandMarginLeft,-ExpandMarginTop);
    public IReadOnlyList<Piece> GetPieces(Vector2 size)
    {
        var shape=new Shape(size+new Vector2(ExpandMarginLeft+ExpandMarginRight,ExpandMarginTop+ExpandMarginBottom),
            Math.Max(0,BorderWidthLeft),Math.Max(0,BorderWidthTop),Math.Max(0,BorderWidthRight),Math.Max(0,BorderWidthBottom),
            Math.Max(0,CornerRadiusTopLeft),Math.Max(0,CornerRadiusTopRight),Math.Max(0,CornerRadiusBottomRight),Math.Max(0,CornerRadiusBottomLeft),AntiAliasing?AntiAliasingSize:0);
        if(_previous==shape)return _pieces;
        _previous=shape;return _pieces=Build(shape);
    }
    private static Piece[] Build(Shape s)
    {
        float w=s.Size.X,h=s.Size.Y;
        if(!float.IsFinite(w)||!float.IsFinite(h)||w<=0||h<=0||w>8192||h>8192)return [];
        if(s.L+s.T+s.R+s.B+s.A+s.C+s.D+s.E==0)return [new(new(0,0,w,h),false)];
        List<Piece> result=[];
        // Pixel-center scan conversion; straight regions collapse to one box per band.
        float radiusMax=Math.Min(w,h)/2;
        float a=Math.Min(s.A,radiusMax),c=Math.Min(s.C,radiusMax),d=Math.Min(s.D,radiusMax),e=Math.Min(s.E,radiusMax);
        float leftRun=0,rightRun=0,innerLeftRun=0,innerRightRun=0,topRun=0;
        bool open=false;
        for(float y=0;y<h;y++)
        {
            float center=Math.Min(y+.5f,h);
            float left=Corner(center,h,a,e),right=w-Corner(center,h,c,d);
            float il=s.L,ir=w-s.R;
            if(center<s.T||center>=h-s.B||ir<=il) il=ir=right;
            else
            {
                float ih=h-s.T-s.B,iy=center-s.T;
                il=Math.Max(left,il+Corner(iy,ih,Math.Max(0,a-Math.Max(s.L,s.T)),Math.Max(0,e-Math.Max(s.L,s.B))));
                ir=Math.Min(right,ir-Corner(iy,ih,Math.Max(0,c-Math.Max(s.R,s.T)),Math.Max(0,d-Math.Max(s.R,s.B))));
                if(ir<il)il=ir=right;
            }
            if(open&&left==leftRun&&right==rightRun&&il==innerLeftRun&&ir==innerRightRun)continue;
            Flush(y);
            (leftRun,rightRun,innerLeftRun,innerRightRun,topRun)=(left,right,il,ir,y);
            open=true;
        }
        Flush(h);
        return result.ToArray();
        void Flush(float end)
        {
            if(!open)return;
            Add(leftRun,innerLeftRun,true);Add(innerLeftRun,innerRightRun,false);Add(innerRightRun,rightRun,true);
            if(s.Aa>0)
            {
                bool borderLeft=innerLeftRun>leftRun,borderRight=innerRightRun<rightRun;
                if(leftRun>0)result.Add(new(new(Math.Max(0,leftRun-s.Aa),topRun,Math.Min(leftRun,s.Aa),end-topRun),borderLeft,.5f));
                if(rightRun<w)result.Add(new(new(rightRun,topRun,Math.Min(w-rightRun,s.Aa),end-topRun),borderRight,.5f));
            }
            void Add(float x,float to,bool border)
            {if(to>x&&end>topRun)result.Add(new(new(x,topRun,to-x,end-topRun),border));}
        }
        static float Corner(float y,float extent,float top,float bottom)
        {
            float r=y<top?top:y>extent-bottom?bottom:0;
            if(r<=0)return 0;
            float distance=y<top?r-y:y-(extent-r);
            return MathF.Max(0,MathF.Ceiling(r-MathF.Sqrt(MathF.Max(0,r*r-distance*distance))-.5f));
        }
    }
}
