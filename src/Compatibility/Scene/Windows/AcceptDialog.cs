namespace Godot;

/// <summary>An embedded modal window that uses the player's single SDL window.</summary>
public class AcceptDialog:Window
{
    private readonly WindowPanel _background;
    private sealed class DialogButton(AcceptDialog dialog):Button
    {
        internal override Vector2 Intrinsic=>base.Intrinsic.Max(new(
            Math.Max(0,dialog.GetThemeConstant("buttons_min_width")),
            Math.Max(0,dialog.GetThemeConstant("buttons_min_height"))));
    }
    private readonly Label _title=new() {HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,MouseFilter=Control.MouseFilterEnum.Ignore};
    private readonly RichTextLabel _message=new() {ScrollActive=false,MouseFilter=Control.MouseFilterEnum.Ignore,
        AutowrapMode=TextServer.AutowrapMode.WordSmart};
    private readonly HBoxContainer _buttons=new() {Alignment=BoxContainer.AlignmentMode.Center};
    private int _buttonGap=-1;
    private readonly Button _ok;
    private Control? _restoreFocus;
    private Vector2I _minimumRequest;
    private bool _visible;
    public int OverlayLayer {get;internal set;}
    internal Rect2 ScreenBox {get;private set;}
    public bool DialogHideOnOk {get;set;}=true;
    public bool DialogCloseOnEscape {get;set;}=true;
    public bool DialogAutowrap
    {
        get=>_message.AutowrapMode!=TextServer.AutowrapMode.Off;
        set=>_message.AutowrapMode=value?TextServer.AutowrapMode.WordSmart:TextServer.AutowrapMode.Off;
    }
    public override string Title {get=>_title.Text;set=>_title.Text=value;}
    public override Vector2I Size {get=>new((int)ScreenBox.Size.X,(int)ScreenBox.Size.Y);set{_minimumRequest=value;Control.InvalidateLayout(this);}}
    public override Vector2I Position {get=>new((int)ScreenBox.Position.X,(int)ScreenBox.Position.Y);set=>throw new NotSupportedException("use PopupCentered for an embedded dialog");}
    public string DialogText
    {
        get=>_message.Text;
        set{_message.Text=value;_message.Visible=value.Length>0;Control.InvalidateLayout(this);}
    }
    public string OkButtonText {get=>_ok.Text;set=>_ok.Text=value;}
    public override bool Visible {get=>_visible;set{if(value)Show();else Hide();}}
    public new static class SignalName
    {
        public const string Confirmed="confirmed",Canceled="canceled",CloseRequested=Window.SignalName.CloseRequested;
    }
    protected override bool DispatchGeneratedSignal(string name,object?[] args)
    {
        if(args.Length==0&&name==SignalName.Confirmed){Confirmed?.Invoke();return true;}
        if(args.Length==0&&name==SignalName.Canceled){Canceled?.Invoke();return true;}
        return base.DispatchGeneratedSignal(name,args);
    }
    public event Action? Confirmed,Canceled;
    public override event Action? VisibilityChanged;
    public event Action<StringName>? CustomAction;
    public AcceptDialog()
    {
        _background=new(this);
        _ok=new DialogButton(this){Name="OK",Text="OK"};
        Exclusive=true;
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
        var button=new DialogButton(this){Text=text};
        _buttons.AddChild(button);
        if(!right)_buttons.MoveChild(button,0);
        button.Pressed+=()=>CustomAction?.Invoke(new StringName(action));
        return button;
    }
    public Button AddCancelButton(string text)
    {
        var cancel=new DialogButton(this){Name="Cancel",Text=text};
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
            _restoreFocus=GetViewport()?.GuiGetFocusOwner();
            _visible=true;RefreshContentVisibility();tree.PushDialog(this);
            Layout2D.Arrange(tree.Root,tree.ViewportSize);
            if(_ok.Visible)_ok.GrabFocus();else _buttons.Children.OfType<Button>().FirstOrDefault(b=>b.Visible)?.GrabFocus();
            VisibilityChanged?.Invoke();
        }
        else Control.InvalidateLayout(this);
    }
    public override void Hide()=>HideCore(true);
    private void HideCore(bool restore)
    {
        if(!_visible)return;
        var tree=GetTree();var focus=GetViewport()?.GuiGetFocusOwner();
        tree?.ActivePopup?.ClosePopup(false);
        _visible=false;tree?.NotifyGuiBranchUnavailable(this);
        if(_visible)return; // A GUI exit callback may have shown it again.
        RefreshContentVisibility();tree?.RemoveDialog(this);
        RestoreModalFocus(focus,ref _restoreFocus,restore);
        VisibilityChanged?.Invoke();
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
        if(!_visible||GetTree()?.IsTopDialog(this)!=true)return;
        if(input is InputEventKey&&input.IsActionPressed("ui_cancel",exactMatch:true)&&DialogCloseOnEscape){Cancel();return;}
        if(Exclusive&&input is InputEventMouseButton b&&!ScreenBox.HasPoint(b.Position))
            GetViewport()?.SetInputAsHandled();
    }

    internal void ArrangeEmbedded(Vector2 viewport,Func<Control,Vector2> measure,Action<Control,Vector2,Vector2> arrange)
    {
        if(!_visible)return;
        float title=FrameHeaderHeight;
        var style=_background.PanelStyle;
        var offset=style?.GetOffset()??default;
        var margins=style?.GetMinimumSize()??default;
        int gap=Math.Max(0,GetThemeConstant("buttons_separation"));
        if(_buttonGap!=gap)
        {
            _buttonGap=gap;
            _buttons.AddThemeConstantOverride("separation",gap);
        }
        var body=GetChildren().OfType<Control>().Where(c=>c.Visible).ToArray();
        var buttonSize=measure(_buttons);
        float messageHeight=_message.Visible?MathF.Min(72,_message.GetContentHeight()):0;
        float messageGap=_message.Visible&&body.Length>0?6:0;
        Vector2 bodySize=default;
        foreach(var control in body)bodySize=bodySize.Max(measure(control));
        float messageWidth=_message.Visible?MathF.Min(530,_message.GetContentWidth()):0;
        Vector2 minimum=(new Vector2(MathF.Max(buttonSize.X,MathF.Max(messageWidth,bodySize.X)),
            buttonSize.Y+gap+messageHeight+messageGap+bodySize.Y)+margins).Max(new(180,100));
        var client=minimum.Max(_minimumRequest).Min(new(viewport.X,MathF.Max(1,viewport.Y-title)));
        var size=client+new Vector2(0,title);
        var at=new Vector2(MathF.Floor((viewport.X-size.X)/2),MathF.Floor((viewport.Y-size.Y)/2));
        var content=at+new Vector2(offset.X,title+offset.Y);
        var inner=(client-margins).Max(Vector2.Zero);
        float buttonsY=MathF.Max(0,inner.Y-buttonSize.Y);
        float bodyTop=messageHeight+messageGap;
        ScreenBox=new(at,size);
        arrange(_background,at,size);
        arrange(_title,at,new(size.X,title));
        if(_message.Visible)arrange(_message,content,new(inner.X,messageHeight));
        foreach(var control in body)
            arrange(control,content+new Vector2(0,bodyTop),new(inner.X,MathF.Max(0,buttonsY-gap-bodyTop)));
        arrange(_buttons,content+new Vector2(0,buttonsY),new(inner.X,buttonSize.Y));
    }

}
public class ConfirmationDialog:AcceptDialog
{
    private readonly Button _cancel;
    public ConfirmationDialog(){Title="Please Confirm...";_cancel=AddCancelButton("Cancel");}
    public Button GetCancelButton()=>_cancel;
    public string CancelButtonText {get=>_cancel.Text;set=>_cancel.Text=value;}
}
