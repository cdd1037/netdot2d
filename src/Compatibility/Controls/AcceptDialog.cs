namespace Godot;

/// <summary>An embedded modal window that uses the player's single SDL window.</summary>
public class AcceptDialog:Window
{
    private readonly ColorRect _background=new() {Color=new(.10f,.12f,.16f)};
    private readonly Label _title=new() {HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,MouseFilter=Control.MouseFilterEnum.Ignore};
    private readonly RichTextLabel _message=new() {ScrollActive=false,MouseFilter=Control.MouseFilterEnum.Ignore,
        AutowrapMode=TextServer.AutowrapMode.WordSmart};
    private readonly HBoxContainer _buttons=new() {Alignment=BoxContainer.AlignmentMode.Center,Separation=12};
    private readonly Button _ok=new() {Name="OK",Text="OK",CustomMinimumSize=new(86,28)};
    private Control? _restoreFocus;
    private Vector2I _minimumRequest;
    private bool _visible;
    public int OverlayLayer {get;internal set;}
    internal Rect2 ScreenBox {get;private set;}
    public bool Exclusive {get;set;}=true;
    public bool DialogHideOnOk {get;set;}=true;
    public bool DialogCloseOnEscape {get;set;}=true;
    public bool DialogAutowrap
    {
        get=>_message.AutowrapMode!=TextServer.AutowrapMode.Off;
        set=>_message.AutowrapMode=value?TextServer.AutowrapMode.WordSmart:TextServer.AutowrapMode.Off;
    }
    public override string Title {get=>_title.Text;set=>_title.Text=value;}
    public override Vector2I Size {get=>new((int)ScreenBox.Size.X,(int)ScreenBox.Size.Y);set{_minimumRequest=value;Control.InvalidateLayout();}}
    public override Vector2I Position {get=>new((int)ScreenBox.Position.X,(int)ScreenBox.Position.Y);set=>throw new NotSupportedException("use PopupCentered for an embedded dialog");}
    public string DialogText
    {
        get=>_message.Text;
        set{_message.Text=value;_message.Visible=value.Length>0;Control.InvalidateLayout();}
    }
    public string OkButtonText {get=>_ok.Text;set=>_ok.Text=value;}
    public override bool Visible {get=>_visible;set{if(value)Show();else Hide();}}
    public event Action? Confirmed,Canceled;
    public override event Action? VisibilityChanged;
    public event Action<StringName>? CustomAction;
    public AcceptDialog()
    {
        Title="Alert!";
        _message.Visible=false;
        AddChild(_background,@internal:InternalMode.Front);
        AddChild(_title,@internal:InternalMode.Front);
        AddChild(_message,@internal:InternalMode.Front);
        AddChild(_buttons,@internal:InternalMode.Back);
        _buttons.AddChild(_ok);_ok.Pressed+=Confirm;
    }
    public Button GetOkButton()=>_ok;
    public Button AddButton(string text,bool right=false,string action="")
    {
        var button=new Button {Text=text,CustomMinimumSize=new(86,28)};
        _buttons.AddChild(button);
        if(!right)_buttons.MoveChild(button,0);
        button.Pressed+=()=>CustomAction?.Invoke(new StringName(action));
        return button;
    }
    public Button AddCancelButton(string text)
    {
        var cancel=new Button {Name="Cancel",Text=text,CustomMinimumSize=new(86,28)};
        _buttons.AddChild(cancel);cancel.Pressed+=Cancel;
        return cancel;
    }
    public void RegisterTextEnter(LineEdit line)=>line.TextSubmitted+=_=>Confirm();
    public override void PopupCentered(Vector2I minSize=default)
    {
        if(minSize.X<0||minSize.Y<0)throw new ArgumentOutOfRangeException(nameof(minSize));
        _minimumRequest=minSize;Show();
    }
    public override void Show()
    {
        if(GetTree() is not {} tree)throw new InvalidOperationException("dialog must enter the scene tree before showing");
        if(!_visible)
        {
            _restoreFocus=tree.Root.GuiGetFocusOwner();
            _visible=true;RefreshChildVisibility(this);tree.PushDialog(this);
            Layout2D.Arrange(tree.Root,tree.ViewportSize);
            if(_ok.Visible)_ok.GrabFocus();else _buttons.Children.OfType<Button>().FirstOrDefault(b=>b.Visible)?.GrabFocus();
            VisibilityChanged?.Invoke();
        }
        else Control.InvalidateLayout();
    }
    public override void Hide()=>HideCore(true);
    private void HideCore(bool restore)
    {
        if(!_visible)return;
        var tree=GetTree();var focus=tree?.Root.GuiGetFocusOwner();
        tree?.ActivePopup?.ClosePopup(false);
        _visible=false;RefreshChildVisibility(this);tree?.RemoveDialog(this);
        if(focus is not null&&IsAncestorOf(focus))focus.ReleaseFocus();
        var target=_restoreFocus;_restoreFocus=null;
        if(restore&&target?.IsInsideTree()==true&&target.IsVisibleInTree())target.GrabFocus();
        VisibilityChanged?.Invoke();
    }
    private static void RefreshChildVisibility(Node node)
    {
        foreach(var child in node.Children)
        {
            if(child is CanvasItem item)item.PrepareVisibility();
            RefreshChildVisibility(child);
        }
    }
    public override void _ExitTree()=>HideCore(true);
    public override bool IsEmbedded()=>true;
    public override void RequestClose()
    {
        if(!_visible)return;
        Cancel();NotifyCloseRequested();
    }
    private void Confirm()
    {
        if(!_visible||_ok.Disabled||!_ok.Visible)return;
        if(DialogHideOnOk)Hide();
        Confirmed?.Invoke();
        GetViewport()?.SetInputAsHandled();
    }
    private void Cancel()
    {
        if(!_visible)return;
        // Godot sends Canceled before its deferred window hide.
        GetTree()?.Defer(Hide);
        Canceled?.Invoke();GetViewport()?.SetInputAsHandled();
    }
    public override void _Input(InputEvent input)
    {
        if(!_visible||GetTree()?.TopDialog!=this)return;
        if(input is InputEventKey {Pressed:true,Echo:false,Keycode:Key.Escape}&&DialogCloseOnEscape){Cancel();return;}
        if(Exclusive&&input is InputEventMouseButton b&&!ScreenBox.HasPoint(b.Position))
            GetViewport()?.SetInputAsHandled();
    }

    internal void ArrangeEmbedded(Vector2 viewport,Func<Control,Vector2> measure,Action<Control,Vector2,Vector2> arrange)
    {
        if(!_visible)return;
        const int padding=12;const float title=28,footer=42;
        var body=GetChildren().OfType<Control>().Where(c=>c.Visible).ToArray();
        Vector2 minimum=new(180,100);
        float messageHeight=0;
        if(_message.Visible)
        {
            messageHeight=MathF.Min(72,_message.GetContentHeight());
            if(body.Length>0)messageHeight+=6;
            minimum=new(MathF.Max(minimum.X,MathF.Min(530,_message.GetContentWidth())+2*padding),
                MathF.Max(minimum.Y,title+footer+messageHeight+padding));
        }
        foreach(var control in body)
        {
            var min=measure(control);
            minimum=new(MathF.Max(minimum.X,min.X+2*padding),MathF.Max(minimum.Y,min.Y+title+footer+padding+messageHeight));
        }
        minimum=new(MathF.Max(minimum.X,measure(_buttons).X+2*padding),minimum.Y);
        var client=new Vector2(MathF.Min(viewport.X,MathF.Max(minimum.X,_minimumRequest.X)),
            MathF.Min(MathF.Max(1,viewport.Y-title),MathF.Max(minimum.Y,_minimumRequest.Y)));
        var size=client+new Vector2(0,title);
        var at=new Vector2(MathF.Floor((viewport.X-size.X)/2),MathF.Floor((viewport.Y-size.Y)/2));
        var width=MathF.Max(0,size.X-2*padding);
        ScreenBox=new(at,size);
        arrange(_background,at,size);
        arrange(_title,at,new(size.X,title));
        if(_message.Visible)arrange(_message,at+new Vector2(padding,title+padding),new(width,messageHeight));
        foreach(var control in body)arrange(control,at+new Vector2(padding,title+padding+messageHeight),
            new(width,MathF.Max(0,size.Y-title-padding-footer-messageHeight)));
        arrange(_buttons,at+new Vector2(padding,MathF.Max(0,size.Y-footer)),new(width,34));
    }

}
public class ConfirmationDialog:AcceptDialog
{
    private readonly Button _cancel;
    public ConfirmationDialog(){Title="Please Confirm...";_cancel=AddCancelButton("Cancel");}
    public Button GetCancelButton()=>_cancel;
    public string CancelButtonText {get=>_cancel.Text;set=>_cancel.Text=value;}
}
