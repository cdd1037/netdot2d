namespace Godot;

public partial class Control:CanvasItem
{
    internal virtual bool ClipsBuiltInDrawing=>false;
    internal virtual bool BuiltInEditKey(InputEventKey key)=>false;
    internal virtual void CancelPointerGesture(){}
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
    public enum FocusModeEnum { None,Click,All,Accessibility }
    public float[] Anchors {get;set;}=[0,0,0,0];
    public float[] Offsets {get;set;}=[0,0,0,0];
    public enum LayoutPreset { TopRight=1,BottomRight=3,Center=8,TopWide=10,FullRect=15 }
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
        var min=preset!=LayoutPreset.FullRect&&resizeMode!=LayoutPresetMode.KeepSize?GetCombinedMinimumSize():default;
        float width=resizeMode is LayoutPresetMode.KeepWidth or LayoutPresetMode.KeepSize?Size.X:min.X;
        float height=resizeMode is LayoutPresetMode.KeepHeight or LayoutPresetMode.KeepSize?Size.Y:min.Y;
        (float[] anchors,float[] offsets) geometry=preset switch
        {
            LayoutPreset.TopRight=>([1,0,1,0],[-margin-width,margin,-(float)margin,margin+height]),
            LayoutPreset.BottomRight=>([1,1,1,1],[-margin-width,-margin-height,-(float)margin,-(float)margin]),
            LayoutPreset.Center=>([.5f,.5f,.5f,.5f],[-width/2,-height/2,width/2,height/2]),
            LayoutPreset.TopWide=>([0,0,1,0],[margin,margin,-(float)margin,margin+height]),
            LayoutPreset.FullRect=>([0,0,1,1],[margin,margin,-(float)margin,-(float)margin]),
            _=>throw new NotSupportedException($"Control layout preset {preset}")
        };
        Anchors=geometry.anchors;Offsets=geometry.offsets;
        UpdateAnchoredGeometry();
    }
    internal void InitializeAnchoredGeometry()
    {
        if(Parent is not Container&&Parent is not Window {ManagedEmbedded:true}&&
            this is not ScrollBar {ManagedByOwner:true})
            Layout2D.ArrangeAnchored(this,AnchorSpace);
    }

    private void UpdateAnchoredGeometry()
    {
        if(Parent is not Container)
            Layout2D.ArrangeAnchored(this,Tree is null?default:AnchorSpace);
        InvalidateLayout();
    }
    public static long LayoutRevision {get;private set;}
    internal static long SharedLayoutRevision {get;private set;}
    internal static Window? LayoutWindow(Node node)=>node.NativeWindowOwner()??node.GetTree()?.Root;
    internal static (ulong Owner,long Shared,long Local) LayoutStamp(Node node)
    {
        var window=LayoutWindow(node);
        return (window?.GetInstanceId()??0,SharedLayoutRevision,window?.LayoutRevision??0);
    }
    internal static void InvalidateSharedLayout()=>InvalidateLayout(null);
    internal static void InvalidateLayout(Node? source)
    {
        LayoutRevision++;
        if(source is not null&&LayoutWindow(source) is {} window)window.LayoutRevision++;
        else SharedLayoutRevision++;
    }
    private protected void InvalidateLayout()=>InvalidateLayout(this);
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
    public static class SignalName
    {
        public const string MouseEntered="mouse_entered",MouseExited="mouse_exited";
    }
    protected override bool DispatchGeneratedSignal(string name,object?[] args)
    {
        if(args.Length==0&&name==SignalName.MouseEntered){MouseEntered?.Invoke();return true;}
        if(args.Length==0&&name==SignalName.MouseExited){MouseExited?.Invoke();return true;}
        return base.DispatchGeneratedSignal(name,args);
    }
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
    private Vector2 AnchorSpace=>Parent switch
    {
        Control control=>control.Size,
        Window {ManagedEmbedded:true} window=>window.Size,
        _=>GetViewportRect().Size
    };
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
    {get=>_focusMode;set{if(_focusMode!=value){_focusMode=value;if(!CanTakeGuiFocus)ReleaseFocus();}}}
    // Screen-reader focus is not available in the standalone host.
    internal bool CanTakeGuiFocus=>FocusMode is FocusModeEnum.Click or FocusModeEnum.All;
    private NodePath?[]? _focusNeighbors;
    private static readonly NodePath EmptyNeighbor=new("");
    public NodePath FocusNeighborLeft {get=>GetFocusNeighbor(Side.Left);set=>SetFocusNeighbor(Side.Left,value);}
    public NodePath FocusNeighborTop {get=>GetFocusNeighbor(Side.Top);set=>SetFocusNeighbor(Side.Top,value);}
    public NodePath FocusNeighborRight {get=>GetFocusNeighbor(Side.Right);set=>SetFocusNeighbor(Side.Right,value);}
    public NodePath FocusNeighborBottom {get=>GetFocusNeighbor(Side.Bottom);set=>SetFocusNeighbor(Side.Bottom,value);}
    public void SetFocusNeighbor(Side side,NodePath neighbor)=>(_focusNeighbors??=new NodePath?[4])[(int)side]=neighbor;
    public NodePath GetFocusNeighbor(Side side)=>_focusNeighbors?[(int)side]??EmptyNeighbor;
    public Control? FindValidFocusNeighbor(Side side)=>UiFocus?.FindNeighbor(this,side);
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
