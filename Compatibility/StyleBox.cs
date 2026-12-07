namespace Godot;

public enum Side:long { Left,Top,Right,Bottom }

// These handles only accept draw commands for the duration of a managed StyleBox callback.
public readonly struct Rid
{
    internal sealed class DrawTarget(Action<Texture2D,Rect2,Rect2,Color,bool> draw)
    {
        internal Action<Texture2D,Rect2,Rect2,Color,bool>? Draw=draw;
    }
    private readonly DrawTarget? _target;
    internal Rid(DrawTarget target)=>_target=target;
    public bool IsValid=>_target?.Draw is not null;
    internal void DrawRegion(Texture2D texture,Rect2 rect,Rect2 source,Color color,bool clip)=>
        (_target?.Draw??throw new InvalidOperationException("StyleBox canvas handle is not active"))(texture,rect,source,color,clip);
}

public class StyleBox:GodotObject,IDisposable
{
    private readonly float[] _content=[-1,-1,-1,-1];
    public float ContentMarginLeft {get=>_content[0];set=>SetContentMargin(Side.Left,value);}
    public float ContentMarginTop {get=>_content[1];set=>SetContentMargin(Side.Top,value);}
    public float ContentMarginRight {get=>_content[2];set=>SetContentMargin(Side.Right,value);}
    public float ContentMarginBottom {get=>_content[3];set=>SetContentMargin(Side.Bottom,value);}
    public float GetContentMargin(Side side)=>_content[(int)side];
    public void SetContentMargin(Side side,float size)
    {
        if(!float.IsFinite(size)||size< -1)throw new ArgumentOutOfRangeException(nameof(size));
        if(_content[(int)side]!=size){_content[(int)side]=size;Control.InvalidateLayout();}
    }
    protected virtual float StyleMargin(Side side)=>0;
    public float GetMargin(Side side)=>_content[(int)side]<0?StyleMargin(side):_content[(int)side];
    public Vector2 GetOffset()=>new(GetMargin(Side.Left),GetMargin(Side.Top));
    public Vector2 GetMinimumSize()=>new(GetMargin(Side.Left)+GetMargin(Side.Right),GetMargin(Side.Top)+GetMargin(Side.Bottom));
    public virtual void _Draw(Rid canvasItem,Rect2 rect){}
    public void DrawCustom(Rect2 rect,Action<Texture2D,Rect2,Rect2,Color,bool> draw)
    {
        var target=new Rid.DrawTarget(draw);
        try {_Draw(new Rid(target),rect);}
        finally {target.Draw=null;}
    }
    public void Dispose(){}
}
public class StyleBoxFlat:StyleBox
{
    public Color BgColor {get;set;}=new(.18f,.18f,.18f);
}
public class StyleBoxEmpty:StyleBox;

public class PanelContainer:Container
{
    public StyleBox Style {get;private set;}=new StyleBoxFlat();
    public void AddThemeStyleboxOverride(StringName name,StyleBox stylebox)
    {
        if(name.Value!="panel")throw new NotSupportedException($"Unsupported panel stylebox: {name}");
        ArgumentNullException.ThrowIfNull(stylebox);
        if(Style!=stylebox){Style=stylebox;InvalidateLayout();}
    }
}
