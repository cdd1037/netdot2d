namespace Godot;

public readonly record struct ActionBinding(int Kind,int Code,int Modifiers=0);
public sealed record InputAction(string Name,float Deadzone,ActionBinding[] Bindings);

public static class InputMap
{
    public static bool HasAction(StringName action)=>Input.State.Has(action.Value);
    public static float ActionGetDeadzone(StringName action)=>Input.State.Deadzone(action.Value);
}
public static class Input
{
    internal static ActionState State {get;private set;}=new([]);
    public static void UseState(ActionState state)=>State=state;
    public enum CursorShape { Arrow,Ibeam,PointingHand,Cross,Wait,Busy,Drag,CanDrop,Forbidden,Vsize,Hsize,Bdiagsize,Fdiagsize,Move,Vsplit,Hsplit,Help }
    public static CursorShape GetCurrentCursorShape()=>SceneTree.Active?.Root.CurrentCursorShape??CursorShape.Arrow;
    public static void SetCustomMouseCursor(Resource? image,CursorShape shape=CursorShape.Arrow,Vector2 hotspot=default)
    {
        if(!Enum.IsDefined(shape))throw new ArgumentOutOfRangeException(nameof(shape));
        using var scratch=image is Image pixels?ImageTexture.CreateFromImage(pixels):null;
        var texture=image switch
        {
            null=>null,Texture2D existing=>existing,Image=>scratch,
            _=>throw new ArgumentException("cursor must be an Image or Texture2D",nameof(image))
        };
        if(texture is not null&&(!float.IsFinite(hotspot.X)||!float.IsFinite(hotspot.Y)||hotspot.X<0||hotspot.Y<0||
            hotspot.X>=texture.GetWidth()||hotspot.Y>=texture.GetHeight()))throw new ArgumentOutOfRangeException(nameof(hotspot));
        if(SceneTree.Active?.Root.Backend is {} backend&&!backend.SetCustomCursor(texture,shape,new((int)hotspot.X,(int)hotspot.Y)))
            GD.PushWarning("Could not set the native mouse cursor.");
    }
    public enum MouseModeEnum { Visible,Hidden,Captured,Confined,ConfinedHidden }
    public static MouseModeEnum MouseMode
    {
        get=>SceneTree.Active?.Root.MouseMode??MouseModeEnum.Visible;
        set{if(SceneTree.Active?.Root is {} window)window.SetMouseMode(value);}
    }
    public static void ParseInputEvent(InputEvent @event)
    {
        ArgumentNullException.ThrowIfNull(@event);
        ObjectDisposedException.ThrowIf(@event.Disposed,@event);
        SceneTree.Active?.GlobalInputPushed?.Invoke(@event);
    }
    public static bool IsKeyPressed(Key key)=>State.KeyPressed((int)key);
    public static bool IsPhysicalKeyPressed(Key key)=>State.PhysicalKeyPressed((int)key);
    public static bool IsMouseButtonPressed(MouseButton button)=>State.MousePressed((int)button);
    public static MouseButtonMask GetMouseButtonMask()=>State.MouseMask;
    // Handheld vibration is optional and has no device on the SDL desktop profile.
    public static void VibrateHandheld(int durationMs=500,float amplitude=-1){}
    public static bool IsActionPressed(StringName action,bool exactMatch=false)=>GetActionStrength(action,exactMatch)>0;
    public static bool IsActionJustPressed(StringName action,bool exactMatch=false)=>State.Edge(action.Value,true,exactMatch);
    public static bool IsActionJustReleased(StringName action,bool exactMatch=false)=>State.Edge(action.Value,false,exactMatch);
    public static float GetActionStrength(StringName action,bool exactMatch=false)=>State.Strength(action.Value,exactMatch);
    public static float GetActionRawStrength(StringName action,bool exactMatch=false)=>GetActionStrength(action,exactMatch);
    public static float GetAxis(StringName negativeAction,StringName positiveAction)=>
        GetActionStrength(positiveAction)-GetActionStrength(negativeAction);
    public static Vector2 GetVector(StringName negativeX,StringName positiveX,StringName negativeY,StringName positiveY,float deadzone=-1)
    {
        float x=GetAxis(negativeX,positiveX),y=GetAxis(negativeY,positiveY);
        float len=MathF.Sqrt(x*x+y*y);
        if(deadzone<0)deadzone=(InputMap.ActionGetDeadzone(negativeX)+InputMap.ActionGetDeadzone(positiveX)+
            InputMap.ActionGetDeadzone(negativeY)+InputMap.ActionGetDeadzone(positiveY))/4;
        if(len<=deadzone||len==0)return default;
        float scale=len>1?1/len:(len-deadzone)/(1-deadzone)/len;
        return new(x*scale,y*scale);
    }
}
