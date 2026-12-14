namespace Godot;

/// <summary>Transient embedded window inside the same SDL window, with outside-click and Escape dismissal.</summary>
public class PopupPanel : Window
{
    private readonly WindowPanel _back;
    private Rect2I _request;
    private Control? _returnFocus;
    private bool _shown;
    internal Rect2 ScreenBox {get;private set;}
    public override bool Visible {get=>_shown;set{if(value)Popup(_request);else Hide();}}
    public override Vector2I Size {get=>new((int)ScreenBox.Size.X,(int)ScreenBox.Size.Y);set{_request=new(_request.Position,value);Control.InvalidateLayout(this);}}
    public override Vector2I Position {get=>new((int)ScreenBox.Position.X,(int)ScreenBox.Position.Y);set{_request=new(value,_request.Size);Control.InvalidateLayout(this);}}
    public event Action? AboutToPopup,PopupHide;
    public override event Action? VisibilityChanged;
    public PopupPanel()
    {
        _back=new(this){Name="PopupPanelBackground",MouseFilter=Control.MouseFilterEnum.Stop};
        AddChild(_back,@internal:InternalMode.Front);
    }
    public override bool IsEmbedded()=>true;
    public override void Popup(Rect2I rect=default)
    {
        if(rect.Size.X<0||rect.Size.Y<0)throw new ArgumentOutOfRangeException(nameof(rect));
        var tree=GetTree()??throw new InvalidOperationException("popup must enter the scene tree before showing");
        _request=rect;
        if(!_shown)
        {
            AboutToPopup?.Invoke();
            if(Tree!=tree)return;
            tree.ActivePopup?.ClosePopup(false);
            tree.ActivePopupPanel?.Hide();
            _returnFocus=GetViewport()?.GuiGetFocusOwner();
            _shown=true;tree.ActivePopupPanel=this;RefreshContentVisibility();
            VisibilityChanged?.Invoke();
        }
        Control.InvalidateLayout(this);tree.Changed();Layout2D.Arrange(tree.Root,tree.ViewportSize);
    }
    public override void Hide()=>Dismiss(true);
    public override void RequestClose(){if(_shown){Hide();NotifyCloseRequested();}}
    public override void _ExitTree()=>Dismiss(false);
    private void Dismiss(bool restoreFocus)
    {
        if(!_shown)return;
        var tree=GetTree();
        var focus=GetViewport()?.GuiGetFocusOwner();
        _shown=false;tree?.NotifyGuiBranchUnavailable(this);
        if(_shown)return; // A GUI exit callback may have popped it up again.
        RefreshContentVisibility();
        if(tree?.ActivePopupPanel==this)tree.ActivePopupPanel=null;
        RestoreModalFocus(focus,ref _returnFocus,restoreFocus);
        Control.InvalidateLayout(this);tree?.Changed();VisibilityChanged?.Invoke();PopupHide?.Invoke();
    }
    public override void _Input(InputEvent input)
    {
        if(!_shown||GetTree()?.ActivePopupPanel!=this)return;
        if(input is InputEventKey&&input.IsActionPressed("ui_cancel",exactMatch:true)||
           input is InputEventMouseButton {Pressed:true} b&&!ScreenBox.HasPoint(b.Position))
        {
            GetViewport()?.SetInputAsHandled();
            Hide();
        }
    }
    internal void ArrangeEmbedded(Vector2 viewport,Func<Control,Vector2> measure,Action<Control,Vector2,Vector2> arrange)
    {
        if(!_shown)return;
        var body=GetChildren().OfType<Control>().Where(c=>c.Visible).ToArray();
        var style=_back.PanelStyle;
        var margins=style?.GetMinimumSize()??default;
        Vector2 size=new(Math.Max(1,_request.Size.X),Math.Max(1,_request.Size.Y));
        foreach(var item in body)size=size.Max(measure(item)+margins);
        size=new(Math.Min(size.X,viewport.X),Math.Min(size.Y,viewport.Y));
        Vector2 pos=new(Math.Clamp(_request.Position.X,0,Math.Max(0,viewport.X-size.X)),
            Math.Clamp(_request.Position.Y,0,Math.Max(0,viewport.Y-size.Y)));
        ScreenBox=new(pos,size);
        arrange(_back,pos,size);
        var clientPosition=pos+(style?.GetOffset()??default);
        var clientSize=(size-margins).Max(Vector2.Zero);
        foreach(var item in body)arrange(item,clientPosition,clientSize);
    }
}
