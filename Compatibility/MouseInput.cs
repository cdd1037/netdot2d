namespace Godot;

public enum MouseButton { None,Left,Right,Middle,WheelUp,WheelDown,WheelLeft,WheelRight,Xbutton1,Xbutton2 }
[Flags]
public enum MouseButtonMask { Left=1,Right=2,Middle=4,MbXbutton1=128,MbXbutton2=256 }
public class InputEvent:GodotObject
{
    public bool Pressed {get;set;}
    public bool IsPressed()=>Pressed;
    public virtual bool IsEcho()=>false;
}
public class InputEventWithModifiers:InputEvent
{
    public bool ShiftPressed {get;set;}
    public bool CtrlPressed {get;set;}
    public bool AltPressed {get;set;}
    public bool MetaPressed {get;set;}
}
public class InputEventMouse:InputEventWithModifiers
{
    public Vector2 Position {get;set;}
    public Vector2 GlobalPosition {get;set;}
    public MouseButtonMask ButtonMask {get;set;}
    public InputEventMouse LocalTo(Vector2 origin)
    {
        var local=(InputEventMouse)MemberwiseClone();
        local.Position-=origin;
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
    private bool _inputHandled;
    public Vector2 MousePosition {get;set;}
    public Func<Control?>? FocusOwner {get;set;}
    public Vector2 GetMousePosition()=>MousePosition;
    public Control? GuiGetFocusOwner()=>FocusOwner?.Invoke();
    public event Action<Control>? GuiFocusChanged;
    internal void NotifyGuiFocusChanged(Control focus)=>GuiFocusChanged?.Invoke(focus);
    public event Action? SizeChanged;
    internal void EmitSizeChanged()=>SizeChanged?.Invoke();
    public Rect2 GetVisibleRect()=>new(Vector2.Zero,Tree?.ViewportSize??default);
    public void BeginInput()=>_inputHandled=false;
    public void SetInputAsHandled()=>_inputHandled=true;
    public bool IsInputHandled()=>_inputHandled;
}
