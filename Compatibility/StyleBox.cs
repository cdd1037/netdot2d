namespace Godot;

public enum Side:long { Left,Top,Right,Bottom }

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
