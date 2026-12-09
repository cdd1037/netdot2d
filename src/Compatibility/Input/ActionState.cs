namespace Godot;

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
