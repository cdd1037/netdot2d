namespace Godot;
public partial class Control:CanvasItem
{
    internal virtual bool ClipsBuiltInDrawing=>false;
    internal virtual bool BuiltInEditKey(InputEventKey key)=>false;
    internal virtual bool BuiltInPointerDown(Vector2 at)=>false;
    public Font? CaptionFont {get;set;}
    public string AccessibilityName {get;set;}="";
    public string TooltipText {get;set;}="";
    public virtual string _GetTooltip(Vector2 atPosition)=>TooltipText;
    public virtual Control? _MakeCustomTooltip(string forText)=>null;
    public string GetTooltip(Vector2 atPosition=default)=>_GetTooltip(atPosition);
    public static class MethodName {public const string GrabFocus="grab_focus";}
    public void CallDeferred(StringName method)
    {
        if(method.Value!=MethodName.GrabFocus)throw new NotSupportedException($"Control deferred method {method}");
        var tree=Tree??SceneTree.Active??throw new InvalidOperationException("no active tree");
        tree.Defer(()=>{if(Tree==tree&&!IsFreed&&!IsQueuedForDeletion())GrabFocus();});
    }

    [Flags] public enum SizeFlags { ShrinkBegin=0,Fill=1,Expand=2,ExpandFill=3,ShrinkCenter=4,ShrinkEnd=8 }
    public SizeFlags SizeFlagsHorizontal {get=>(SizeFlags)HorizontalFlags;set{HorizontalFlags=(int)value;InvalidateLayout();}}
    public SizeFlags SizeFlagsVertical {get=>(SizeFlags)VerticalFlags;set{VerticalFlags=(int)value;InvalidateLayout();}}
    public enum FocusModeEnum { None,Click,All }
    public float[] Anchors {get;set;}=[0,0,0,0];
    public float[] Offsets {get;set;}=[0,0,0,0];
    public enum LayoutPreset { TopRight=1,FullRect=15 }
    public enum LayoutPresetMode { Minsize,KeepWidth,KeepHeight,KeepSize }
    public float AnchorLeft {get=>Anchors[0];set=>SetAnchor(0,value);}
    public float AnchorTop {get=>Anchors[1];set=>SetAnchor(1,value);}
    public float AnchorRight {get=>Anchors[2];set=>SetAnchor(2,value);}
    public float AnchorBottom {get=>Anchors[3];set=>SetAnchor(3,value);}
    public float OffsetLeft {get=>Offsets[0];set=>SetOffset(0,value);}
    public float OffsetTop {get=>Offsets[1];set=>SetOffset(1,value);}
    public float OffsetRight {get=>Offsets[2];set=>SetOffset(2,value);}
    public float OffsetBottom {get=>Offsets[3];set=>SetOffset(3,value);}
    private void SetAnchor(int edge,float value)
    {
        int opposite=(edge+2)%4;
        if(Anchors[edge]==value)return;
        Anchors[edge]=value;
        if(edge<2?value>Anchors[opposite]:value<Anchors[opposite])Anchors[opposite]=value;
        if(Tree is not null)UpdateAnchoredGeometry();
        else InvalidateLayout();
    }
    private void SetOffset(int edge,float value)
    {
        if(Offsets[edge]==value)return;
        Offsets[edge]=value;
        UpdateAnchoredGeometry();
    }
    public void SetAnchorsAndOffsetsPreset(LayoutPreset preset,LayoutPresetMode resizeMode=LayoutPresetMode.Minsize,int margin=0)
    {
        if(!Enum.IsDefined(resizeMode))throw new ArgumentOutOfRangeException(nameof(resizeMode));
        switch(preset)
        {
            case LayoutPreset.FullRect:
                Anchors=[0,0,1,1];
                Offsets=[margin,margin,-(float)margin,-(float)margin];
                break;
            case LayoutPreset.TopRight:
                var min=GetCombinedMinimumSize();
                float width=resizeMode is LayoutPresetMode.KeepWidth or LayoutPresetMode.KeepSize?Size.X:min.X;
                float height=resizeMode is LayoutPresetMode.KeepHeight or LayoutPresetMode.KeepSize?Size.Y:min.Y;
                Anchors=[1,0,1,0];
                Offsets=[-margin-width,margin,-(float)margin,margin+height];
                break;
            default:throw new NotSupportedException($"Control layout preset {preset}");
        }
        UpdateAnchoredGeometry();
    }
    private void UpdateAnchoredGeometry()
    {
        if(Parent is not Container)
            Layout2D.ArrangeAnchored(this,Tree is null?default:AnchorSpace);
        InvalidateLayout();
    }
    public static long LayoutRevision {get;private set;}
    internal static void InvalidateLayout()=>LayoutRevision++;
    private Vector2 _minimum;
    public Vector2 Minimum {get=>_minimum;set{if(_minimum!=value){_minimum=value;InvalidateLayout();}}}
    private Vector2 _measuredMinimum,_signaledMinimum;
    private SceneTree? _minimumScheduleOwner;
    public event Action? MinimumSizeChanged;
    public virtual Vector2 GetMinimumSize()=>Intrinsic;
    public Vector2 GetCombinedMinimumSize()=>Layout2D.Measure(this);
    public void ResetSize()=>Size=GetCombinedMinimumSize();
    internal void TrackMinimum(Vector2 value)
    {
        _measuredMinimum=value;
        if(MinimumSizeChanged is null){_signaledMinimum=value;return;}
        if(_signaledMinimum==value||Tree is not {} tree||_minimumScheduleOwner==tree)return;
        _minimumScheduleOwner=tree;
        tree.Defer(()=>
        {
            if(_minimumScheduleOwner!=tree)return;
            _minimumScheduleOwner=null;
            if(Tree!=tree||_signaledMinimum==_measuredMinimum)return;
            _signaledMinimum=_measuredMinimum;
            MinimumSizeChanged?.Invoke();
        });
    }
    internal virtual Vector2 Intrinsic=>default;
    public Vector2 CustomMinimumSize {get=>Minimum;set=>Minimum=value;}
    protected override void OnCanvasVisibilityChanged()
    {
        InvalidateLayout();
        if(!IsVisibleInTree())ReleaseFocus();
    }
    public event Action<InputEvent>? GuiInput;
    public virtual void _GuiInput(InputEvent @event){}
    public void ReceiveGuiInput(InputEvent @event)
    {
        GuiInput?.Invoke(@event);
        if(GetViewport() is { } view&&!view.IsInputHandled())_GuiInput(@event);
    }
    public void AcceptEvent()=>GetViewport()?.SetInputAsHandled();
    public enum MouseFilterEnum { Stop,Pass,Ignore }
    public enum MouseBehaviorRecursiveEnum { Inherited,Disabled,Enabled }
    private MouseBehaviorRecursiveEnum _mouseBehavior;
    public MouseBehaviorRecursiveEnum MouseBehaviorRecursive
    {
        get=>_mouseBehavior;
        set{if(_mouseBehavior!=value){_mouseBehavior=value;InvalidateLayout();}}
    }
    public MouseFilterEnum GetMouseFilterWithOverride()
    {
        for(Control? p=this;p is not null;p=p.Parent as Control)
        {
            if(p._mouseBehavior==MouseBehaviorRecursiveEnum.Disabled)return MouseFilterEnum.Ignore;
            if(p._mouseBehavior==MouseBehaviorRecursiveEnum.Enabled)break;
        }
        return MouseFilter;
    }
    public enum CursorShape { Arrow,Ibeam,PointingHand,Cross,Wait,Busy,Drag,CanDrop,Forbidden,Vsize,Hsize,Bdiagsize,Fdiagsize,Move,Vsplit,Hsplit,Help }
    public CursorShape MouseDefaultCursorShape {get;set;}
    private MouseFilterEnum _mouseFilter=MouseFilterEnum.Stop;
    public MouseFilterEnum MouseFilter {get=>_mouseFilter;set{if(_mouseFilter!=value){_mouseFilter=value;InvalidateLayout();}}}
    private bool _hovered;
    public const int NotificationMouseEnter=41,NotificationMouseExit=42,NotificationScrollBegin=47,NotificationScrollEnd=48;
    public event Action? MouseEntered,MouseExited;
    public bool IsHovered()=>_hovered;
    public void NotifyMouseOver(bool hovered)
    {
        if(_hovered==hovered)return;
        _hovered=hovered;
        if(IsFreed)return;
        _Notification(hovered?NotificationMouseEnter:NotificationMouseExit);
        if(hovered)MouseEntered?.Invoke();else MouseExited?.Invoke();
    }
    public int HorizontalFlags {get;set;}=1;
    public int VerticalFlags {get;set;}=1;
    public float Stretch {get;set;}=1;
    public float SizeFlagsStretchRatio {get=>Stretch;set{if(float.IsFinite(value)&&value>0){Stretch=value;InvalidateLayout();}}}
    private Vector2 _position,_size;
    private Vector2 AnchorSpace=>Parent is Control c?c.Size:Tree?.ViewportSize??default;
    public Vector2 Position
    {
        get=>_position;
        set{if(_position!=value)SetScriptPosition(value);}
    }
    private void SetScriptPosition(Vector2 value)
    {
        var space=AnchorSpace;var end=value+_size;
        Offsets=[value.X-Anchors[0]*space.X,value.Y-Anchors[1]*space.Y,
            end.X-Anchors[2]*space.X,end.Y-Anchors[3]*space.Y];
        SetLayoutPosition(value);InvalidateLayout();
    }
    internal void PositionAfterReparent(Vector2 global)=>SetScriptPosition(ParentCanvasItemTransform.AffineInverse()*global-InternalTransform.Origin);
    public Vector2 Size
    {
        get=>_size;
        set
        {
            if(_size==value)return;
            var space=AnchorSpace;var end=_position+value;
            Offsets=[Offsets[0],Offsets[1],end.X-Anchors[2]*space.X,end.Y-Anchors[3]*space.Y];
            SetLayoutSize(value);InvalidateLayout();
        }
    }
    internal void SetLayoutPosition(Vector2 value)=>_position=value;
    public const int NotificationResized=40;
    internal void SetLayoutSize(Vector2 value){if(_size==value)return;_size=value;QueueRedraw();_Notification(NotificationResized);Resized?.Invoke();}
    public event Action? Resized;
    public enum GrowDirection { Begin,End,Both }
    public GrowDirection GrowHorizontal {get;set;}=GrowDirection.End;
    public GrowDirection GrowVertical {get;set;}=GrowDirection.End;
    private Vector2 _scale=Vector2.One,_pivot;
    private float _rotation;
    public Vector2 Scale
    {
        get=>_scale;
        set
        {
            if(!float.IsFinite(value.X)||!float.IsFinite(value.Y))throw new ArgumentOutOfRangeException(nameof(value));
            static float Safe(float v)=>MathF.Abs(v)<1e-5f?MathF.CopySign(1e-5f,v):v;
            var next=new Vector2(Safe(value.X),Safe(value.Y));
            if(_scale!=next){_scale=next;InvalidateLayout();}
        }
    }
    public Vector2 PivotOffset {get=>_pivot;set{if(_pivot!=value){_pivot=value;InvalidateLayout();}}}
    public float Rotation {get=>_rotation;set{if(_rotation!=value){_rotation=value;InvalidateLayout();}}}
    public float RotationDegrees {get=>Rotation*(180/MathF.PI);set=>Rotation=value*(MathF.PI/180);}
    private Transform2D InternalTransform
    {
        get
        {
            var basis=new Transform2D(_rotation,_scale,0,Vector2.Zero);
            return basis with {Origin=_pivot-basis.BasisXform(_pivot)};
        }
    }
    protected override Transform2D LocalCanvasTransform
    {
        get{var transform=InternalTransform;return transform with {Origin=transform.Origin+Position};}
    }
    public Vector2 GlobalPosition
    {
        get=>GetGlobalTransform().Origin;
        set=>Position=ParentCanvasItemTransform.AffineInverse()*value-InternalTransform.Origin;
    }
    private FocusModeEnum _focusMode;
    public FocusModeEnum FocusMode
    {get=>_focusMode;set{if(_focusMode!=value){_focusMode=value;if(value==FocusModeEnum.None)ReleaseFocus();}}}
    public bool HasFocus()=>UiFocus?.Focused==this;
    public bool HasVisibleFocus()=>HasFocus()&&UiFocus?.FocusHidden!=true;
    public void GrabFocus(bool hideFocus=false)=>UiFocus?.Set(this,hideFocus:hideFocus);
    public void ReleaseFocus()=>UiFocus?.Clear(this);
    public event Action? FocusEntered;
    public event Action? FocusExited;
    public void _Focus(bool entered){if(entered)FocusEntered?.Invoke();else FocusExited?.Invoke();}
    internal UiFocus? UiFocus {get;set;}
    public bool ClipContents {get;set;}
    public bool MouseForcePassScrollEvents {get;set;}=true;
    public Rect2 GetGlobalRect()=>new(GlobalPosition,Size);
    public UiRect Bounds=>new(GlobalPosition.X,GlobalPosition.Y,Size.X,Size.Y);
    public UiRect CanvasBounds(Vector2 size)
    {
        var t=GetGlobalTransformWithCanvas();
        var a=t.Origin;var b=t*new Vector2(size.X,0);
        var c=t*new Vector2(0,size.Y);var d=t*size;
        float x=MathF.Min(MathF.Min(a.X,b.X),MathF.Min(c.X,d.X)),y=MathF.Min(MathF.Min(a.Y,b.Y),MathF.Min(c.Y,d.Y));
        return new(x,y,MathF.Max(MathF.Max(a.X,b.X),MathF.Max(c.X,d.X))-x,MathF.Max(MathF.Max(a.Y,b.Y),MathF.Max(c.Y,d.Y))-y);
    }
    public bool HasVisiblePoint(float x,float y)=>HasPoint(x,y)&&(AncestorClip()?.Contains(x,y)??true);
    public Rect2 GetRect()=>new(Position,Size);
    public virtual bool _HasPoint(Vector2 point)=>new Rect2(Vector2.Zero,Size).HasPoint(point);
    public bool HasPoint(float x,float y)=>_HasPoint(CanvasToLocal(new(x,y)));
}
public class Button:BaseButton
{
    private string _text="";
    private static readonly string[] ButtonStates=["normal","hover","pressed","hover_pressed","disabled"];
    private bool _clipText;
    private TextServer.OverrunBehavior _overrun;
    public bool ClipText {get=>_clipText;set{if(value!=_clipText){_clipText=value;InvalidateLayout();QueueRedraw();}}}
    public TextServer.OverrunBehavior TextOverrunBehavior {get=>_overrun;set{if(value!=_overrun){_overrun=value;InvalidateLayout();QueueRedraw();}}}
    private TextServer.AutowrapMode _autowrap;
    public TextServer.AutowrapMode AutowrapMode
    {
        get=>_autowrap;
        set{if(_autowrap!=value){_autowrap=value;InvalidateLayout();QueueRedraw();}}
    }
    public string Language {get;set;}="";
    public bool HasThemeCaption=>(UsesThemedText||AutowrapMode!=TextServer.AutowrapMode.Off||ClipText||TextOverrunBehavior!=TextServer.OverrunBehavior.NoTrimming)&&UsesHostCaption;
    internal virtual bool UsesHostCaption=>true;
    public string Text {get=>_text;set{if(_text!=value){_text=value;InvalidateLayout();QueueRedraw();}}}
    public HorizontalAlignment Alignment {get;set;}=HorizontalAlignment.Center;
    public bool Flat {get;set;}
    private Texture2D? _icon;
    private bool _expandIcon;
    public Texture2D? Icon {get=>_icon;set{if(_icon!=value){_icon=value;InvalidateLayout();}}}
    public bool ExpandIcon {get=>_expandIcon;set{if(_expandIcon!=value){_expandIcon=value;InvalidateLayout();}}}
    public HorizontalAlignment IconAlignment {get;set;}
    private string IndicatorName(bool pressed)=>this is CheckBox&&ButtonGroup is not null?
        pressed?"radio_checked":"radio_unchecked":pressed?"checked":"unchecked";
    internal Texture2D? IndicatorIcon(bool pressed)
    {
        string normal=IndicatorName(pressed);
        return (Disabled?FindThemeIcon(normal+"_disabled"):null)??FindThemeIcon(normal);
    }
    private static readonly string[] BoxIndicators=["checked","unchecked","checked_disabled","unchecked_disabled",
        "radio_checked","radio_unchecked","radio_checked_disabled","radio_unchecked_disabled"];
    internal Vector2 IndicatorSize
    {
        get
        {
            Vector2 size=default;
            if(this is CheckBox)
            {
                foreach(string name in BoxIndicators)Grow(FindThemeIcon(name));
            }
            else if(this is CheckButton)
            {
                Grow(IndicatorIcon(true));Grow(IndicatorIcon(false));
            }
            return FitIndicator(size);
            void Grow(Texture2D? icon)
            {
                if(icon is not null)size=new(MathF.Max(size.X,icon.GetWidth()),MathF.Max(size.Y,icon.GetHeight()));
            }
        }
    }
    internal Vector2 FitIndicator(Vector2 size)
    {
        int cap=GetThemeConstant("icon_max_width");
        return cap>0&&size.X>cap?size*(cap/size.X):size;
    }
    public Vector2 CaptionIndicatorReserve
    {
        get
        {
            if(this is not (CheckBox or CheckButton))return default;
            float width=IndicatorSize.X;
            float gap=Text.Length>0?Math.Max(0,FindThemeConstant("h_separation")??4):0;
            return this switch {CheckBox=>new(width>0?width+gap:18,0),CheckButton=>new(0,width>0?width+gap:30),_=>default};
        }
    }
    public StyleBox? StyleOverride(string state)=>FindStyleBox(state);
    public Vector2 FitIcon(Vector2 available)
    {
        if(_icon is not {} texture)return default;
        var raw=texture.GetSize();
        if(raw.X<=0||raw.Y<=0)return default;
        float fit=_expandIcon?MathF.Min(available.X/raw.X,available.Y/raw.Y):1;
        int maxWidth=GetThemeConstant("icon_max_width");
        if(maxWidth>0)fit=MathF.Min(fit,maxWidth/raw.X);
        return new(MathF.Round(raw.X*fit,MidpointRounding.AwayFromZero),MathF.Round(raw.Y*fit,MidpointRounding.AwayFromZero));
    }
    public Color IconTint(string state)
    {
        if(FindThemeColor("icon_"+state+"_color") is {} color)return color;
        return state=="disabled"?new Color(1,1,1,.4f):Colors.White;
    }
    public Vector2 CaptionIconInsets(Vector2 available)
    {
        if(Text.Length==0||IconAlignment==HorizontalAlignment.Center)return default;
        var icon=FitIcon(available);
        if(icon.X<=0||icon.Y<=0)return default;
        float inset=icon.X+Math.Max(0,FindThemeConstant("h_separation")??4);
        return IconAlignment==HorizontalAlignment.Right?new(0,inset):new(inset,0);
    }
    protected virtual Vector2 UnstyledButtonPadding=>default;
    private Vector2? _measuredButtonPadding;
    private bool AlignToLargestStylebox=>GetThemeConstant("align_to_largest_stylebox")!=0;
    public Button()
    {
        MouseEntered+=DrawStateChanged;
        MouseExited+=DrawStateChanged;
    }
    protected override void DrawStateChanged()
    {
        base.DrawStateChanged();
        if(Tree is not null&&!AlignToLargestStylebox&&_measuredButtonPadding is {} measured
           && (CurrentButtonStyle?.GetMinimumSize()??UnstyledButtonPadding)!=measured)InvalidateLayout();
    }
    public StyleBox? CurrentButtonStyle
    {
        get
        {
            string state=GetDrawMode() switch
            {
                DrawMode.Disabled=>"disabled",DrawMode.Pressed=>"pressed",DrawMode.Hover=>"hover",
                DrawMode.HoverPressed=>"hover_pressed",_=>"normal"
            };
            return FindStyleBox(state)??(state=="hover_pressed"?FindStyleBox("pressed"):null)??FindStyleBox("normal");
        }
    }
    private (Vector2 Offset,Vector2 Padding)? StyledButtonInsets()
    {
        if(!AlignToLargestStylebox)
        {
            var style=CurrentButtonStyle;
            return style is null?null:(style.GetOffset(),style.GetMinimumSize());
        }
        float left=0,top=0,right=0,bottom=0;bool styled=false;
        foreach(string state in ButtonStates)
            if(FindStyleBox(state) is {} style)
            {
                left=MathF.Max(left,style.GetMargin(Side.Left));
                top=MathF.Max(top,style.GetMargin(Side.Top));
                right=MathF.Max(right,style.GetMargin(Side.Right));
                bottom=MathF.Max(bottom,style.GetMargin(Side.Bottom));
                styled=true;
            }
        return styled?(new(left,top),new(left+right,top+bottom)):null;
    }
    protected Vector2 ButtonPadding
    {
        get
        {
            var value=StyledButtonInsets()?.Padding??UnstyledButtonPadding;
            _measuredButtonPadding=value;
            return value;
        }
    }
    public Rect2 ButtonContentArea(Vector2 unstyledPadding)
    {
        var (offset,padding)=StyledButtonInsets()??(unstyledPadding/2,unstyledPadding);
        return new(offset,Size-padding);
    }
    // Caption layout is independent of whether the runtime or the control draws it.
    protected Vector2 MeasureButtonContent(string caption,Texture2D? texture)
    {
        var text=Vector2.Zero;
        if(caption.Length>0&&FindThemeFont() is {} font)
        {
            int px=GetThemeFontSize("font_size");
            text=font.GetStringSize(caption.Replace('\n',' ').Replace('\r',' '),fontSize:px);
        }
        if(ClipText||TextOverrunBehavior!=TextServer.OverrunBehavior.NoTrimming||AutowrapMode!=TextServer.AutowrapMode.Off)text.X=0;
        if(!ExpandIcon&&texture is not null)
        {
            var icon=FitIndicator(texture.GetSize());
            text=new(IconAlignment==HorizontalAlignment.Center?MathF.Max(text.X,icon.X):
                text.X+icon.X+(caption.Length>0?Math.Max(0,FindThemeConstant("h_separation")??4):0),MathF.Max(text.Y,icon.Y));
        }
        var reserve=CaptionIndicatorReserve;
        return new(text.X+reserve.X+reserve.Y,MathF.Max(text.Y,IndicatorSize.Y));
    }
    internal override Vector2 Intrinsic=>ButtonPadding+MeasureButtonContent(Text,Icon);

}
public abstract class BoxContainer(bool vertical):Container
{
    public bool Vertical {get;}=vertical;
    public enum AlignmentMode { Begin,Center,End }
    private AlignmentMode _alignment;
    public AlignmentMode Alignment
    {
        get=>_alignment;
        set{if(_alignment!=value){_alignment=value;InvalidateLayout();}}
    }
    private int _separation=4;
    public int Separation
    {
        get=>FindThemeConstant("separation")??_separation;
        set{if(_separation!=value){_separation=value;InvalidateLayout();}}
    }
}
public class HBoxContainer():BoxContainer(false);
public class VBoxContainer():BoxContainer(true);

public sealed class UiFocus(IReadOnlyList<Control> controls)
{
    private IReadOnlyList<Control> _controls=controls;
    internal void Rebind(IReadOnlyList<Control> next)
    {
        _controls=next;
        if(Focused is {} focused&&!next.Contains(focused))Clear(focused);
        Attach();
    }
    public Control? Focused {get;private set;}
    internal bool FocusHidden {get;private set;}
    public void Attach(){foreach(var c in _controls)c.UiFocus=this;}
    public void Retain(Control? c){if(c is not null&&_controls.Contains(c))Focused=c;}
    internal void Clear(Control c)
    {
        if(Focused!=c)return;
        Focused=null;FocusHidden=false;c._Focus(false);
    }
    public void Set(Control c,bool allowDisabled=false,bool hideFocus=false)
    {
        if(c.FocusMode==Control.FocusModeEnum.None||!c.IsVisibleInTree()||!c.CanProcess()||c.GetTree()?.AllowsModalInput(c)==false||
            !allowDisabled&&c is BaseButton {Disabled:true})return;
        FocusHidden=hideFocus;
        if(c==Focused)return;
        var old=Focused;Focused=c;old?._Focus(false);c._Focus(true);
        if(Focused==c)c.GetViewport()?.NotifyGuiFocusChanged(c);
        for(var p=c.Parent;p is not null;p=p.Parent)
            if(p is ScrollContainer {FollowFocus:true} scroll)scroll.EnsureControlVisible(c);
    }
    public void Tab(bool reverse)
    {
        var candidates=_controls.Where(c=>c.FocusMode==Control.FocusModeEnum.All&&c.IsVisibleInTree()&&c.CanProcess()&&c.GetTree()?.AllowsModalInput(c)!=false&&c is not BaseButton {Disabled:true}).ToArray();
        if(candidates.Length==0)return;
        int i=Array.IndexOf(candidates,Focused);
        Set(candidates[i<0?(reverse?candidates.Length-1:0):
            (i+(reverse?-1:1)+candidates.Length)%candidates.Length]);
    }
}

public static partial class Layout2D
{
    public static void Arrange(Node root,Vector2 viewport)
    {
        // A flow obtains its width from its parent; measured row height then travels back up.
        for(int pass=0;pass<4;pass++)
        {
            long before=HFlowContainer.WrapRevision;
            Walk(root,viewport,false);
            if(before==HFlowContainer.WrapRevision)break;
        }
    }
    private static void Walk(Node node,Vector2 space,bool boxManaged)
    {
        if(node is PopupPanel popup)
        {
            popup.ArrangeEmbedded(popup.GetTree()?.ViewportSize??space,Measure,(control,at,size)=>
            {
                control.SetLayoutPosition(at);control.SetLayoutSize(size);Walk(control,size,true);
            });
            return;
        }
        if(node is AcceptDialog dialog)
        {
            dialog.ArrangeEmbedded(dialog.GetTree()?.ViewportSize??space,Measure,(control,at,size)=>
            {
                control.SetLayoutPosition(at);control.SetLayoutSize(size);Walk(control,size,true);
            });
            return;
        }
        if(node is SubViewport viewport)
        {
            var size=viewport.GetVisibleRect().Size;
            foreach(var child in viewport.Children)Walk(child,size,false);
            return;
        }
        if(node is Window {UsesNativeSurface:true} native)
        {
            Vector2 dimensions=new(native.Size.X,native.Size.Y);
            if(native.Visible)foreach(var child in native.GetChildren())Walk(child,dimensions,false);
            return;
        }
        if(node is Window {ManagedEmbedded:true} window)
        {
            window.ArrangeWindow((control,at,size)=>
            {
                control.SetLayoutPosition(at);control.SetLayoutSize(size);Walk(control,size,true);
            },(child,size)=>Walk(child,size,false));
            return;
        }
        if(node is Control c)
        {
            if(!boxManaged&&c is not ScrollBar {ManagedByOwner:true})ArrangeAnchored(c,space);
            space=c.Size;
            if(c is SubViewportContainer container&&container.ChildViewport is {} rendered)
                container.UpdateChildSize(rendered);
            if(node is ScrollContainer scroll){SortScroll(scroll);scroll.NotifySortChildren();return;}
            if(node is HSplitContainer split){SortSplit(split);return;}
            if(node is HFlowContainer flow){SortFlow(flow);return;}
            if(node is TabContainer tabs)
            {
                if(tabs.GetCurrentTabControl() is {} page)
                {
                    var margins=tabs.Body?.GetMinimumSize()??default;
                    var offset=tabs.Body?.GetOffset()??default;
                    var header=new Vector2(0,tabs.HeaderHeight);
                    page.SetLayoutPosition(offset+new Vector2(0,tabs.ContentTop));
                    page.SetLayoutSize(Max(Measure(page),tabs.Size-margins-header));
                    Walk(page,page.Size,true);
                }
                foreach(var child in tabs.Children)if(child is not Control)Walk(child,tabs.Size,false);
                return;
            }
            if(node is BoxContainer box){Sort(box);return;}
            if(node is MarginContainer or CenterContainer or GridContainer or PanelContainer){SortCommon(c);return;}
        }
        foreach(var child in node.Children)Walk(child,space,false);
    }
    internal static void ArrangeAnchored(Control c,Vector2 space)
    {
        var a=c.Anchors;var o=c.Offsets;var min=Measure(c);
        var left=a[0]*space.X+o[0];var top=a[1]*space.Y+o[1];
        float rawW=a[2]*space.X+o[2]-left,rawH=a[3]*space.Y+o[3]-top;
        float w=Math.Max(min.X,rawW),h=Math.Max(min.Y,rawH);
        static float Shift(Control.GrowDirection dir,float added)=>dir==Control.GrowDirection.Begin?added:dir==Control.GrowDirection.Both?added/2:0;
        c.SetLayoutPosition(new(left-Shift(c.GrowHorizontal,w-rawW),top-Shift(c.GrowVertical,h-rawH)));
        c.SetLayoutSize(new(w,h));
    }
    internal static Vector2 Measure(Control node)
    {
        var size=MeasureCore(node);
        node.TrackMinimum(size);
        return size;
    }
    private static Vector2 MeasureCore(Control node)
    {
        if(node is ScrollContainer scroll)return Max(node.Minimum,MeasureScroll(scroll));
        if(node is HSplitContainer split)
        {
            float x=0,y=0;int paneCount=0;
            foreach(var pane in ChildrenOf(split))
            {
                var min=Measure(pane);x+=min.X;y=MathF.Max(y,min.Y);paneCount++;
            }
            return Max(node.Minimum,new(x+Math.Max(0,paneCount-1)*split.Separation,y));
        }
        if(node is TabContainer tabs)
        {
            var min=Vector2.Zero;
            foreach(var page in tabs.Pages)
                if(page.Visible||tabs.UseHiddenTabsForMinSize)min=Max(min,Measure(page));
            return Max(node.Minimum,min+(tabs.Body?.GetMinimumSize()??default)+new Vector2(0,tabs.HeaderHeight));
        }
        if(node is HFlowContainer flow)
        {
            float width=0;foreach(var child in ChildrenOf(flow))width=MathF.Max(width,Measure(child).X);
            return Max(node.Minimum,new(width,flow.MeasuredHeight));
        }
        if(node is not BoxContainer box)
            return Max(node.Minimum,MeasureCommon(node));
        float main=0,cross=0;int count=0;
        foreach(var child in ChildrenOf(box))
        {
            var min=Measure(child);main+=Axis(min,box.Vertical);
            cross=Math.Max(cross,Axis(min,!box.Vertical));count++;
        }
        if(count>1) main+=(count-1)*box.Separation;
        var v=Point(main,cross,box.Vertical);
        return new(Math.Max(v.X,box.Minimum.X),Math.Max(v.Y,box.Minimum.Y));
    }
    private static void SortSplit(HSplitContainer split)
    {
        var panes=ChildrenOf(split).ToArray();
        if(panes.Length<2)
        {
            split.ClearGrip();
            if(panes.Length==1)Place(panes[0],Vector2.Zero,split.Size);
            return;
        }
        if(panes.Length>2)throw new NotSupportedException("only a two-pane HSplitContainer is supported");
        float left=split.Repartition(panes[0],panes[1],Measure(panes[0]).X,Measure(panes[1]).X);
        float rightStart=left+split.Separation;
        Place(panes[0],Vector2.Zero,new(left,split.Size.Y));
        Place(panes[1],new(rightStart,0),new(MathF.Max(0,split.Size.X-rightStart),split.Size.Y));
    }
    private static Vector2 ScrollContent(ScrollContainer scroll)
    {
        Vector2 size=default;
        foreach(var child in ChildrenOf(scroll))size=Max(size,Measure(child));
        return size;
    }
    private static Vector2 MeasureScroll(ScrollContainer scroll)
    {
        var c=ScrollContent(scroll);
        var h=scroll.HorizontalScrollMode;var v=scroll.VerticalScrollMode;
        float minX=h is ScrollContainer.ScrollMode.Disabled or ScrollContainer.ScrollMode.MaximizeFirst?c.X:0;
        float minY=v is ScrollContainer.ScrollMode.Disabled or ScrollContainer.ScrollMode.MaximizeFirst?c.Y:0;
        if(minX>0&&(ScrollContainer.Shows(v,c.Y,scroll.Size.Y)||v==ScrollContainer.ScrollMode.Reserve))minX+=scroll.VThickness+scroll.HSeparation;
        if(minY>0&&(ScrollContainer.Shows(h,c.X,scroll.Size.X)||h==ScrollContainer.ScrollMode.Reserve))minY+=scroll.HThickness+scroll.VSeparation;
        return new(minX,minY);
    }
    private static void SortScroll(ScrollContainer scroll)
    {
        scroll.SetExtents(ScrollContent(scroll));
        foreach(var child in ChildrenOf(scroll))
        {
            var m=Measure(child);
            var room=new Vector2((child.HorizontalFlags&2)!=0?Math.Max(m.X,scroll.ViewSize.X):m.X,
                (child.VerticalFlags&2)!=0?Math.Max(m.Y,scroll.ViewSize.Y):m.Y);
            Place(child,new(-scroll.ScrollHorizontal,-scroll.ScrollVertical),room);
        }
    }
    private static float Axis(Vector2 v,bool vertical)=>vertical?v.Y:v.X;
    private static Vector2 Point(float main,float cross,bool vertical)=>vertical?new(cross,main):new(main,cross);
    private static int Flags(Control c,bool vertical)=>vertical?c.VerticalFlags:c.HorizontalFlags;

    private static void Sort(BoxContainer b)
    {
        var children=ChildrenOf(b);
        int count=children.Length;
        if(count==0)return;
        var minima=children.Select(Measure).ToArray();
        var lengths=minima.Select(v=>Axis(v,b.Vertical)).ToArray();
        var expandable=children.Select(c=>(Flags(c,b.Vertical)&2)!=0 && c.Stretch>0).ToArray();
        float span=Axis(b.Size,b.Vertical)-b.Separation*(count-1);
        float available=Math.Max(span,lengths.Sum());
        // Pool flexible space; remove children whose share would violate their minimum.
        while(true)
        {
            float pool=available,weight=0;
            for(int i=0;i<count;i++){if(expandable[i])weight+=children[i].Stretch;else pool-=lengths[i];}
            if(weight<=0)break;
            bool retry=false;
            for(int i=0;i<count;i++)
                if(expandable[i]&&pool*children[i].Stretch/weight<lengths[i])
                {expandable[i]=false;retry=true;}
            if(retry)continue;
            float remainder=0;
            for(int i=0;i<count;i++)if(expandable[i])
            {
                float raw=pool*children[i].Stretch/weight+remainder;
                lengths[i]=MathF.Floor(raw+0.0001f);remainder=raw-lengths[i];
            }
            break;
        }
        float spare=Math.Max(0,MathF.Floor(span)-lengths.Sum());
        float cursor=b.Alignment switch {BoxContainer.AlignmentMode.Center=>MathF.Floor(spare/2),BoxContainer.AlignmentMode.End=>spare,_=>0};
        for(int i=0;i<count;i++)
        {
            var c=children[i];var m=minima[i];
            float cross=MathF.Floor(Axis(b.Size,!b.Vertical));
            var mainFit=Fit(lengths[i],Axis(m,b.Vertical),Flags(c,b.Vertical));
            var crossFit=Fit(cross,Axis(m,!b.Vertical),Flags(c,!b.Vertical));
            c.SetLayoutPosition(Point(cursor+mainFit.Offset,crossFit.Offset,b.Vertical));
            c.SetLayoutSize(Point(mainFit.Size,crossFit.Size,b.Vertical));
            Walk(c,c.Size,true);
            cursor+=lengths[i]+b.Separation;
        }
        foreach(var child in b.Children)if(child is not Control)Walk(child,b.Size,false);
    }
    private static (float Offset,float Size) Fit(float room,float min,int flags)=>(flags&1)!=0?(0,Math.Max(room,min)):
        (flags&8)!=0?(room-min,min):(flags&4)!=0?(MathF.Floor((room-min)/2),min):(0,min);
}
