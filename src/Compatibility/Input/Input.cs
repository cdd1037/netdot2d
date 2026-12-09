namespace Godot;

public readonly record struct StringName(string Value)
{
    public static implicit operator StringName(string value)=>new(value);
    public override string ToString()=>Value;
}
public readonly record struct ActionBinding(int Kind,int Code);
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
    public static bool IsKeyPressed(Key key)=>State.KeyPressed((int)key);
    public static bool IsPhysicalKeyPressed(Key key)=>State.PhysicalKeyPressed((int)key);
    public static bool IsMouseButtonPressed(MouseButton button)=>State.MousePressed((int)button);
    public static MouseButtonMask GetMouseButtonMask()=>State.MouseMask;
    // Handheld vibration is optional and has no device on the SDL desktop profile.
    public static void VibrateHandheld(int durationMs=500,float amplitude=-1){}
    public static bool IsActionPressed(StringName action,bool exactMatch=false)=>GetActionStrength(action,exactMatch)>0;
    public static bool IsActionJustPressed(StringName action,bool exactMatch=false)=>State.Edge(action.Value,true);
    public static bool IsActionJustReleased(StringName action,bool exactMatch=false)=>State.Edge(action.Value,false);
    public static float GetActionStrength(StringName action,bool exactMatch=false)=>State.Strength(action.Value);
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
public static class Engine
{
    private static double _timeScale=1;
    public static double TimeScale
    {
        get=>_timeScale;
        set
        {
            if(!double.IsFinite(value)||value<0)throw new ArgumentOutOfRangeException(nameof(value));
            _timeScale=value;
        }
    }
    public static SceneTree? GetMainLoop()=>SceneTree.Active;
    public static bool IsInPhysicsFrame()=>Input.State.InPhysics;
    public static long GetPhysicsFrames()=>Input.State.PhysicsFrames;
    public static long GetProcessFrames()=>Input.State.ProcessFrames;
    public static bool IsEmbeddedInEditor()=>false;
    internal static double ProcessDelta {get;set;}
}
public sealed class ActionState
{
    private sealed class Entry(InputAction spec)
    {
        public InputAction Spec=spec;
        public float Strength;
        public byte Frame,Physics; // bit 0 = pressed; bit 1 = released.
    }
    private readonly Dictionary<string,Entry> _entries;
    private readonly HashSet<ActionBinding> _held=[];
    public bool InPhysics {get;private set;}
    public long PhysicsFrames {get;private set;}
    public long ProcessFrames {get;private set;}
    public ActionState(IEnumerable<InputAction> source)=>_entries=source.ToDictionary(a=>a.Name,a=>new Entry(a),StringComparer.Ordinal);
    private int _modifiers;
    public void SetModifiers(int value)=>_modifiers=value&15;
    private int Modifier(int key)=>((Godot.Key)key) switch {Godot.Key.Shift=>1,Godot.Key.Ctrl=>2,Godot.Key.Alt=>4,Godot.Key.Meta=>8,_=>0};
    public bool KeyPressed(int key)=>Modifier(key) is >0 and var bit?(_modifiers&bit)!=0:_held.Contains(new(0,key));
    public bool PhysicalKeyPressed(int key)=>Modifier(key) is >0 and var bit?(_modifiers&bit)!=0:_held.Contains(new(1,key));
    public bool Has(string? name)=>name is not null&&_entries.ContainsKey(name);
    internal bool EventMatches(InputEvent source,string? name,bool exactMatch)
    {
        if(exactMatch&&source is InputEventWithModifiers {ShiftPressed:true} or InputEventWithModifiers {CtrlPressed:true}
            or InputEventWithModifiers {AltPressed:true} or InputEventWithModifiers {MetaPressed:true})return false;
        if(name is not null&&_entries.TryGetValue(name,out var entry))
            return entry.Spec.Bindings.Any(binding=>source switch
            {
                InputEventKey key=>binding.Kind switch {0=>(int)key.Keycode==binding.Code,1=>(int)key.PhysicalKeycode==binding.Code,_=>false},
                InputEventMouseButton mouse=>binding.Kind==2&&(int)mouse.ButtonIndex==binding.Code,
                _=>false
            });
        if(source is not InputEventKey keyboard)return false;
        return name switch
        {
            "ui_cancel"=>keyboard.Keycode==Godot.Key.Escape,
            "ui_accept"=>keyboard.Keycode is Godot.Key.Enter or Godot.Key.KpEnter or Godot.Key.Space,
            "ui_text_submit"=>keyboard.Keycode is Godot.Key.Enter or Godot.Key.KpEnter,
            "ui_select"=>keyboard.Keycode==Godot.Key.Space,
            "ui_left"=>keyboard.Keycode==Godot.Key.Left,
            "ui_right"=>keyboard.Keycode==Godot.Key.Right,
            "ui_up"=>keyboard.Keycode==Godot.Key.Up,
            "ui_down"=>keyboard.Keycode==Godot.Key.Down,
            _=>false
        };
    }
    public float Deadzone(string? name)=>name is not null&&_entries.TryGetValue(name,out var e)?e.Spec.Deadzone:0;
    public float Strength(string? name)=>name is not null&&_entries.TryGetValue(name,out var e)?e.Strength:0;
    public bool Edge(string? name,bool down)=>name is not null&&_entries.TryGetValue(name,out var e)&&
        ((InPhysics?e.Physics:e.Frame)&(down?1:2))!=0;

    public void Key(int logical,int physical,bool down)
    {
        if(logical!=0)Set(new(0,logical),down);
        if(physical!=0)Set(new(1,physical),down);
        Recompute();
    }
    public MouseButtonMask MouseMask {get;private set;}
    public bool MousePressed(int button)=>(MouseMask&InputEventMouse.MaskFor((MouseButton)button))!=0;
    public void Mouse(int index,bool down)
    {
        var mask=InputEventMouse.MaskFor((MouseButton)index);
        MouseMask=down?MouseMask|mask:MouseMask&~mask;
        Set(new(2,index),down);Recompute();
    }
    public void Reset(){_held.Clear();_modifiers=0;MouseMask=0;Recompute();}
    private void Set(ActionBinding code,bool down){if(down)_held.Add(code);else _held.Remove(code);}
    private void Recompute()
    {
        foreach(var e in _entries.Values)
        {
            float current=0;
            foreach(var b in e.Spec.Bindings)if(_held.Contains(b)){current=1;break;}
            if(current==e.Strength)continue;
            byte bit=current>0?(byte)1:(byte)2;
            e.Strength=current;e.Frame|=bit;e.Physics|=bit;
        }
    }
    public void Enter(bool physics)
    {
        InPhysics=physics;
        if(physics)PhysicsFrames++;else ProcessFrames++;
    }
    public void Leave()
    {
        foreach(var e in _entries.Values)
        {
            if(InPhysics)e.Physics=0;else e.Frame=0;
        }
        InPhysics=false;
    }
}
public sealed class FrameLoop
{
    private readonly double _step;
    private double _accumulator;
    public FrameLoop(int hz)
    {
        if(hz is <1 or >240)throw new ArgumentOutOfRangeException(nameof(hz));
        _step=1.0/hz;
    }
    public void Tick(Node root,ActionState input,double elapsed)
    {
        if(!double.IsFinite(elapsed)||elapsed<0)throw new ArgumentOutOfRangeException(nameof(elapsed));
        elapsed=Math.Min(elapsed,.25);
        _accumulator+=elapsed;
        int count=0;
        while(_accumulator+1e-12>=_step&&count<8)
        {
            Dispatch(root,input,_step,true);
            _accumulator=Math.Max(0,_accumulator-_step);count++;
        }
        if(count==8&&_accumulator>=_step)_accumulator%=_step;
        Dispatch(root,input,elapsed,false);
    }
    private static void Dispatch(Node root,ActionState input,double rawDelta,bool physics)
    {
        double delta=rawDelta*Engine.TimeScale;
        if(!physics)Engine.ProcessDelta=delta;
        input.Enter(physics);
        try
        {
            var tree=root.Tree;
            if(tree is null){DispatchDetached(root,delta,physics);return;}
            tree.EmitFrame(physics);
            var phase=physics?tree.FrameUpdates.Fixed:tree.FrameUpdates.Idle;
            var ordered=phase.Begin();
            try
            {
                foreach(var entry in ordered)
                {
                    var node=entry.Node;
                    if(node.Tree!=tree||(root!=tree.Root&&root!=node&&!root.IsAncestorOf(node))||
                        (!entry.CanRunInternal(physics)&&!entry.CanRunScript(physics))||!node.CanProcess())continue;
                    if(entry.CanRunInternal(physics))node.UpdateInternalFrame(delta,rawDelta,physics);
                    if(node.Tree!=tree||!entry.CanRunScript(physics))continue;
                    if(physics)node._PhysicsProcess(delta);else node._Process(delta);
                }
            }
            finally{phase.End();}
            tree.AdvanceScheduled(delta,rawDelta,physics);
        }
        finally{input.Leave();}
    }
    private static void DispatchDetached(Node node,double delta,bool physics)
    {
        if(physics){if(node.WantsPhysics)node._PhysicsProcess(delta);}
        else if(node.WantsProcess)node._Process(delta);
        if(node.Tree is null)
            foreach(var child in node.Children)
                if(child.Parent==node&&child.Tree is null)DispatchDetached(child,delta,physics);
    }
}
