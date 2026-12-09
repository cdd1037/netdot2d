namespace Godot;

/// <summary>Transient embedded window inside the same SDL window, with outside-click and Escape dismissal.</summary>
public class PopupPanel : Window
{
    private readonly Panel _back=new() {Name="PopupPanelBackground",MouseFilter=Control.MouseFilterEnum.Stop};
    private Rect2I _request;
    private Control? _returnFocus;
    private bool _shown;
    internal Rect2 ScreenBox {get;private set;}
    public override bool Visible {get=>_shown;set{if(value)Popup(_request);else Hide();}}
    public override Vector2I Size {get=>new((int)ScreenBox.Size.X,(int)ScreenBox.Size.Y);set{_request=new(_request.Position,value);Control.InvalidateLayout();}}
    public override Vector2I Position {get=>new((int)ScreenBox.Position.X,(int)ScreenBox.Position.Y);set{_request=new(value,_request.Size);Control.InvalidateLayout();}}
    public event Action? AboutToPopup,PopupHide;
    public override event Action? VisibilityChanged;
    public PopupPanel()=>AddChild(_back,@internal:InternalMode.Front);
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
            _shown=true;tree.ActivePopupPanel=this;RefreshChildVisibility(this);
            VisibilityChanged?.Invoke();
        }
        Control.InvalidateLayout();tree.Changed();Layout2D.Arrange(tree.Root,tree.ViewportSize);
    }
    public override void Hide()=>Dismiss(true);
    public override void RequestClose(){if(_shown){Hide();NotifyCloseRequested();}}
    public override void _ExitTree()=>Dismiss(false);
    private void Dismiss(bool restoreFocus)
    {
        if(!_shown)return;
        var tree=GetTree();
        var focus=GetViewport()?.GuiGetFocusOwner();
        _shown=false;RefreshChildVisibility(this);
        if(tree?.ActivePopupPanel==this)tree.ActivePopupPanel=null;
        if(focus is not null&&IsAncestorOf(focus))focus.ReleaseFocus();
        var target=_returnFocus;_returnFocus=null;
        if(restoreFocus&&target?.IsInsideTree()==true&&target.IsVisibleInTree())target.GrabFocus();
        Control.InvalidateLayout();tree?.Changed();VisibilityChanged?.Invoke();PopupHide?.Invoke();
    }
    private static void RefreshChildVisibility(Node node)
    {
        foreach(var child in node.Children)
        {
            if(child is CanvasItem item)item.PrepareVisibility();
            RefreshChildVisibility(child);
        }
    }
    public override void _Input(InputEvent input)
    {
        if(!_shown||GetTree()?.ActivePopupPanel!=this)return;
        if(input is InputEventKey {Pressed:true,Echo:false,Keycode:Key.Escape}||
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
        Vector2 size=new(Math.Max(1,_request.Size.X),Math.Max(1,_request.Size.Y));
        foreach(var item in body)
        {
            var min=measure(item);size=new(Math.Max(size.X,min.X),Math.Max(size.Y,min.Y));
        }
        size=new(Math.Min(size.X,viewport.X),Math.Min(size.Y,viewport.Y));
        Vector2 pos=new(Math.Clamp(_request.Position.X,0,Math.Max(0,viewport.X-size.X)),
            Math.Clamp(_request.Position.Y,0,Math.Max(0,viewport.Y-size.Y)));
        ScreenBox=new(pos,size);
        _back.Theme=(Parent as Control)?.NearestTheme();
        arrange(_back,pos,size);
        foreach(var item in body)arrange(item,pos,size);
    }
}
