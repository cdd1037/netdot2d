namespace Godot;

public enum MouseButton { None,Left,Right,Middle,WheelUp,WheelDown,WheelLeft,WheelRight,Xbutton1,Xbutton2 }
[Flags]
public enum MouseButtonMask { Left=1,Right=2,Middle=4,MbXbutton1=128,MbXbutton2=256 }
public class InputEvent:Resource
{
    public const int DeviceIdEmulation=-1;
    public int Device {get;set;}
    public bool Pressed {get;set;}
    public bool IsPressed()=>Pressed;
    public bool IsActionPressed(StringName action,bool allowEcho=false,bool exactMatch=false)=>
        Pressed&&(allowEcho||!IsEcho())&&Input.State.EventMatches(this,action.Value,exactMatch);
    public virtual bool IsEcho()=>false;
}
public class InputEventWithModifiers:InputEvent
{
    public bool ShiftPressed {get;set;}
    public bool CtrlPressed {get;set;}
    public bool AltPressed {get;set;}
    public bool MetaPressed {get;set;}
}
public class InputEventJoypadButton:InputEvent
{
    public int ButtonIndex {get;set;}
    public float Pressure {get;set;}
}
public class InputEventMouse:InputEventWithModifiers
{
    public int WindowId {get;set;}
    public Vector2 Position {get;set;}
    public Vector2 GlobalPosition {get;set;}
    public MouseButtonMask ButtonMask {get;set;}
    public InputEventMouse LocalTo(Vector2 origin)
    {
        var local=(InputEventMouse)MemberwiseClone();
        local.Position-=origin;
        return local;
    }
    public InputEventMouse LocalTo(Transform2D transform)
    {
        var local=(InputEventMouse)MemberwiseClone();
        local.Position=transform*Position;
        if(local is InputEventMouseMotion motion)motion.Relative=transform.BasisXform(motion.Relative);
        return local;
    }
    public static MouseButtonMask MaskFor(MouseButton button)=>
        button is >= MouseButton.Left and <= MouseButton.Xbutton2?(MouseButtonMask)(1<<((int)button-1)):0;
}
public class InputEventMouseButton:InputEventMouse
{
    public MouseButton ButtonIndex {get;set;}
    public bool DoubleClick {get;set;}
    public double Factor {get;set;}=1;
}
public class InputEventMouseMotion:InputEventMouse
{
    public Vector2 Relative {get;set;}
    public Vector2 ScreenRelative {get;set;}
}

public class Viewport:Node
{
    private ViewportTexture? _texture;
    public ViewportTexture GetTexture()=>_texture??=new(this);
    public void PushInput(InputEvent @event,bool inLocalCoords=false)
    {
        ArgumentNullException.ThrowIfNull(@event);
        ObjectDisposedException.ThrowIf(@event.Disposed,@event);
        Tree?.ViewportInputPushed?.Invoke(this,@event,inLocalCoords);
    }
    public void WarpMouse(Vector2 position)
    {
        if(this is Window window)window.Backend?.WarpMouse(window.GetStretchTransform()*position);
    }
    private bool _guiDisableInput;
    public bool GuiDisableInput
    {
        get=>_guiDisableInput;
        set
        {
            if(_guiDisableInput==value)return;
            _guiDisableInput=value;Control.InvalidateLayout(this);
            if(value)Tree?.NotifyGuiBranchUnavailable(this,SceneTree.GuiInterruption.InputDisabled);
        }
    }
    private bool _inputHandled,_queryingDrag;
    private Variant _dragData;
    private Control? _pendingDragPreview;
    public bool GuiIsDragging()=>_dragData.VariantType!=Variant.Type.Nil;
    public Variant GuiGetDragData()=>_dragData;
    internal Action<Control,Variant,Control?>? ForceDragRequested {get;set;}
    internal void BeginForcedGuiDrag(Variant data)=>_dragData=data;
    public void SetGuiDragPreview(Control preview)
    {
        if(!_queryingDrag||preview.IsInsideTree()||preview.Parent is not null||preview.IsFreed)
            throw new InvalidOperationException("drag preview must be detached and set during _GetDragData");
        if(_pendingDragPreview!=preview)_pendingDragPreview?.Free();
        _pendingDragPreview=preview;
    }
    public bool BeginGuiDrag(Control source,Vector2 local,out Control? preview)
    {
        preview=null;
        if(_queryingDrag||GuiIsDragging())return false;
        _queryingDrag=true;
        try
        {
            _dragData=source._GetDragData(local);
            if(!GuiIsDragging())return false;
            preview=_pendingDragPreview;_pendingDragPreview=null;return true;
        }
        finally
        {
            _pendingDragPreview?.Free();_pendingDragPreview=null;_queryingDrag=false;
        }
    }
    public void EndGuiDrag()=>_dragData=default;
    private readonly List<Camera2D> _cameras=[];
    internal Camera2D? Camera {get;private set;}
    internal void AddCamera(Camera2D camera){camera.InitializeCamera();_cameras.Add(camera);SelectCamera();}
    internal void RemoveCamera(Camera2D camera){_cameras.Remove(camera);SelectCamera();}
    internal void MakeCurrent(Camera2D camera){if(camera.Enabled&&_cameras.Contains(camera))UseCamera(camera);}
    private void UseCamera(Camera2D? camera)
    {
        if(Camera==camera)return;
        var previous=Camera;Camera=camera;
        previous?.RefreshFrameUpdates();camera?.RefreshFrameUpdates();
    }
    internal void SelectCamera()
    {
        if(Camera is not {Enabled:true} current||!_cameras.Contains(current))UseCamera(_cameras.FirstOrDefault(c=>c.Enabled));
    }
    public Transform2D CanvasTransform=>Camera?.View(GetVisibleRect().Size)??Transform2D.Identity;
    public Vector2 MousePosition {get;set;}
    public Func<Control?>? FocusOwner {get;set;}
    internal Func<Control?>? HoveredControl {get;set;}
    public Control? GuiGetHoveredControl()=>HoveredControl?.Invoke();
    public Vector2 GetMousePosition()=>MousePosition;
    public Control? GuiGetFocusOwner()=>FocusOwner?.Invoke();
    public event Action<Control>? GuiFocusChanged;
    internal void NotifyGuiFocusChanged(Control focus)=>GuiFocusChanged?.Invoke(focus);
    public event Action? SizeChanged;
    internal void EmitSizeChanged()=>SizeChanged?.Invoke();
    public Rect2 GetVisibleRect()=>new(Vector2.Zero,this switch
    {
        Window {UsesNativeSurface:true} native=>native.NativeCanvasSize??(Vector2)native.Size,
        SubViewport offscreen=>new Vector2(offscreen.Size.X,offscreen.Size.Y),
        _=>Tree?.ViewportSize??default
    });
    public void BeginInput()=>_inputHandled=false;
    public void SetInputAsHandled()=>_inputHandled=true;
    public bool IsInputHandled()=>_inputHandled;
}
