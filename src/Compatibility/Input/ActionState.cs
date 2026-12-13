using Keycode=Godot.Key;

namespace Godot;

public sealed class ActionState
{
    private sealed class Entry(InputAction spec)
    {
        public InputAction Spec=spec;
        public float Strength;
        // Exactness belongs to the last matching action event, as in Godot,
        // not to a second, independently pressed action.
        public bool Exact;
        public byte Frame,Physics; // bit 0 = pressed; bit 1 = released.
    }
    private readonly Dictionary<string,Entry> _entries;
    private readonly HashSet<ActionBinding> _held=[];
    public bool InPhysics {get;private set;}
    public long PhysicsFrames {get;private set;}
    public long ProcessFrames {get;private set;}
    public ActionState(IEnumerable<InputAction> source)
    {
        _entries=source.ToDictionary(a=>a.Name,a=>new Entry(a),StringComparer.Ordinal);
        foreach(var spec in DesktopDefaults)
            _entries.TryAdd(spec.Name,new(spec));
    }

    // One keyboard-only table for both event matching and polling. The
    // project-supplied action wins, including an explicitly empty action.
    private static readonly InputAction[] DesktopDefaults=
    [
        Keys("ui_accept",Key(Keycode.Enter),Key(Keycode.KpEnter),Key(Keycode.Space)),
        Keys("ui_select",Key(Keycode.Space)),
        Keys("ui_cancel",Key(Keycode.Escape)),
        OperatingSystem.IsMacOS()
            ?Keys("ui_close_dialog",Key(Keycode.W,8),Key(Keycode.Escape))
            :Keys("ui_close_dialog",Key(Keycode.Escape)),
        Keys("ui_focus_next",Key(Keycode.Tab)),
        Keys("ui_focus_prev",Key(Keycode.Tab,1)),
        Keys("ui_left",Key(Keycode.Left)),Keys("ui_right",Key(Keycode.Right)),
        Keys("ui_up",Key(Keycode.Up)),Keys("ui_down",Key(Keycode.Down)),
        Keys("ui_page_up",Key(Keycode.Pageup)),Keys("ui_page_down",Key(Keycode.Pagedown)),
        Keys("ui_home",Key(Keycode.Home)),Keys("ui_end",Key(Keycode.End)),
        Keys("ui_text_submit",Key(Keycode.Enter),Key(Keycode.KpEnter)),
        OperatingSystem.IsMacOS()
            ?Keys("ui_toggle_fullscreen",Key(Keycode.F,10),Key(Keycode.Enter,4))
            :Keys("ui_toggle_fullscreen",Key(Keycode.Enter,4)),
    ];
    private static InputAction Keys(string name,params ActionBinding[] bindings)=>new(name,.5f,bindings);
    private static ActionBinding Key(Keycode key,int mods=0)=>new(0,(int)key,mods);

    private int _modifiers;
    public void SetModifiers(int value)
    {
        value&=15;
        if(value==_modifiers)return;
        _modifiers=value;
        Recompute();
    }
    private int Modifier(int key)=>((Godot.Key)key) switch {Godot.Key.Shift=>1,Godot.Key.Ctrl=>2,Godot.Key.Alt=>4,Godot.Key.Meta=>8,_=>0};
    public bool KeyPressed(int key)=>Modifier(key) is >0 and var bit?(_modifiers&bit)!=0:_held.Contains(new(0,key));
    public bool PhysicalKeyPressed(int key)=>Modifier(key) is >0 and var bit?(_modifiers&bit)!=0:_held.Contains(new(1,key));
    public bool Has(string? name)=>name is not null&&_entries.ContainsKey(name);
    internal bool EventMatches(InputEvent source,string? name,bool exactMatch)
    {
        int modifiers=source is InputEventWithModifiers m
            ? (m.ShiftPressed?1:0)|(m.CtrlPressed?2:0)|(m.AltPressed?4:0)|(m.MetaPressed?8:0) : 0;
        if(name is null||!_entries.TryGetValue(name,out var entry))return false;
        var (logical,physical,mouse)=source switch
        {
            InputEventKey key=>((int)key.Keycode,(int)key.PhysicalKeycode,0),
            InputEventMouseButton button=>(0,0,(int)button.ButtonIndex),
            _=>(0,0,0)
        };
        foreach(var binding in entry.Spec.Bindings)
            if(MatchesCode(binding,logical,physical,mouse)&&
                (exactMatch?binding.Modifiers==modifiers:!source.Pressed||HasModifiers(modifiers,binding.Modifiers)))
                return true;
        return false;
    }

    private static bool HasModifiers(int mods,int required)=>(mods&required)==required;
    private static bool MatchesCode(ActionBinding binding,int logical,int physical,int mouse)=>
        binding.Code!=0&&(binding.Kind switch {0=>binding.Code==logical,1=>binding.Code==physical,2=>binding.Code==mouse,_=>false});
    public float Deadzone(string? name)=>name is not null&&_entries.TryGetValue(name,out var e)?e.Spec.Deadzone:0;
    public float Strength(string? name,bool exactMatch=false)=>
        name is not null&&_entries.TryGetValue(name,out var e)&&(!exactMatch||e.Exact)?e.Strength:0;
    public bool Edge(string? name,bool down,bool exactMatch=false)=>
        name is not null&&_entries.TryGetValue(name,out var e)&&(!exactMatch||e.Exact)&&
        ((InPhysics?e.Physics:e.Frame)&(down?1:2))!=0;

    public void Key(int logical,int physical,bool down)
    {
        if(logical!=0)Set(new(0,logical),down);
        if(physical!=0)Set(new(1,physical),down);
        Recompute(logical,physical,down:down);
    }
    public MouseButtonMask MouseMask {get;private set;}
    public bool MousePressed(int button)=>(MouseMask&InputEventMouse.MaskFor((MouseButton)button))!=0;
    public void Mouse(int index,bool down)
    {
        var mask=InputEventMouse.MaskFor((MouseButton)index);
        MouseMask=down?MouseMask|mask:MouseMask&~mask;
        Set(new(2,index),down);Recompute(mouse:index,down:down);
    }
    public void Reset(){_held.Clear();_modifiers=0;MouseMask=0;Recompute();}
    private void Set(ActionBinding code,bool down){if(down)_held.Add(code);else _held.Remove(code);}
    private void Recompute(int logical=0,int physical=0,int mouse=0,bool down=false)
    {
        foreach(var e in _entries.Values)
        {
            bool held=false,heldExact=false,eventMatched=false,eventExact=false;
            foreach(var b in e.Spec.Bindings)
            {
                bool modifiersMatch=HasModifiers(_modifiers,b.Modifiers);
                bool exact=_modifiers==b.Modifiers;
                if(modifiersMatch&&_held.Contains(new(b.Kind,b.Code)))
                {held=true;heldExact|=exact;}
                if((!down||modifiersMatch)&&MatchesCode(b,logical,physical,mouse))
                {eventMatched=true;eventExact|=exact;}
            }
            if(eventMatched)e.Exact=eventExact;
            float current=held?1:0;
            if(current==e.Strength)continue;
            if(!eventMatched&&held)e.Exact=heldExact; // Modifier-only activation while a key is held.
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
