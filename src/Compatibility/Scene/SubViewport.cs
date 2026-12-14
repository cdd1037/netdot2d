namespace Godot;

/// <summary>An independently sized 2D canvas. Its contents are displayed through a ViewportTexture.</summary>
public class SubViewport:Viewport
{
    public enum UpdateMode { Disabled,Once,WhenVisible,WhenParentVisible,Always }
    private Vector2I _size=new(512,512);
    internal UiFocus InputFocus {get;}=new([]);
    public SubViewport()=>FocusOwner=()=>InputFocus.Focused is { } control&&control.IsInsideTree()&&control.IsVisibleInTree()?control:null;
    internal bool TextureObserved {get;set;}

    public Vector2I Size
    {
        get=>_size;
        set
        {
            if(value.X is <2 or >4096||value.Y is <2 or >4096)
                throw new ArgumentOutOfRangeException(nameof(value),"SubViewport size must be 2–4096 pixels per axis");
            if(_size==value)return;
            _size=value;
            Control.InvalidateLayout(this);EmitSizeChanged();
        }
    }

    public bool TransparentBg {get;set;}
    private UpdateMode _updateMode=UpdateMode.WhenVisible;
    internal ulong UpdateModeRevision {get;private set;}
    public UpdateMode RenderTargetUpdateMode
    {
        get=>_updateMode;
        set
        {
            if(value==_updateMode)return;
            _updateMode=value;UpdateModeRevision++;
        }
    }
}

public class ViewportTexture:Texture2D
{
    private Viewport? View {get;}
    internal SubViewport? Source=>View as SubViewport;
    public ViewportTexture():base("",0,0){}
    internal ViewportTexture(Viewport source):this()=>View=source;
    public NodePath ViewportPath {get;set;}=new("");
    public override int GetWidth()=>Source?.Size.X??(int)(View?.GetVisibleRect().Size.X??0);
    public override int GetHeight()=>Source?.Size.Y??(int)(View?.GetVisibleRect().Size.Y??0);
    public override Image? GetImage()=>View is {} view?view.Tree?.ViewportReadback?.Invoke(view):null;
}

public class SubViewportContainer:Container
{
    public SubViewportContainer()
    {
        FocusMode=FocusModeEnum.Click;
        FocusExited+=()=>
        {
            if(ChildViewport?.InputFocus is {} focus&&focus.Focused is {} previous)focus.Clear(previous);
        };
    }
    internal override void OnEnteringTree()
    {
        base.OnEnteringTree();
        SyncViewportUpdateMode();
    }

    protected override void OnCanvasVisibilityChanged()
    {
        if(Tree is not null)SyncViewportUpdateMode();
        base.OnCanvasVisibilityChanged();
    }

    private void SyncViewportUpdateMode()
    {
        // This is a visibility-transition policy, not a per-frame override.
        // Scripts may pick a different mode after the transition.
        if(ChildViewport is {} child)
            child.RenderTargetUpdateMode=IsVisibleInTree()?SubViewport.UpdateMode.Always:SubViewport.UpdateMode.Disabled;
    }

    private bool _stretch;
    private int _stretchShrink=1;
    public new bool Stretch {get=>_stretch;set{if(_stretch!=value){_stretch=value;InvalidateLayout();}}}
    public int StretchShrink
    {
        get=>_stretchShrink;
        set
        {
            if(value<1)throw new ArgumentOutOfRangeException(nameof(value));
            if(_stretchShrink!=value){_stretchShrink=value;InvalidateLayout();}
        }
    }
    internal SubViewport? ChildViewport
    {
        get
        {
            SubViewport? first=null;
            var children=GetChildren();
            for(int i=0;i<children.Count;i++)
            {
                if(children[i] is not SubViewport child)continue;
                if(first is not null)throw new NotSupportedException($"{Name}: one SubViewport per container is supported");
                first=child;
            }
            return first;
        }
    }
    internal override Vector2 Intrinsic=>!Stretch&&ChildViewport is {} v?v.GetTexture().GetSize():default;
    internal void UpdateChildSize(SubViewport child)
    {
        if(Stretch)
            child.Size=new(Math.Clamp((int)Size.X/StretchShrink,2,4096),Math.Clamp((int)Size.Y/StretchShrink,2,4096));
    }
}
