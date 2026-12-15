using Keycode = Godot.Key;

namespace Godot;

public sealed class ActionState
{
    private sealed class Entry(InputAction spec)
    {
        public readonly InputAction Spec = spec;
        public float Strength;
        // Exactness belongs to the last matching action event, as in Godot,
        // not to a second, independently pressed action.
        public bool Exact;
        public byte Frame, Physics; // bit 0 = pressed; bit 1 = released.
    }
    private readonly Dictionary<string, Entry> _entries;
    private readonly HashSet<ActionBinding> _held = [];
    private readonly Dictionary<ActionBinding, List<Entry>> _byButton = [];
    private readonly List<Entry> _frameEdges = [], _physicsEdges = [];
    public bool InPhysics { get; private set; }
    public long PhysicsFrames { get; private set; }
    public long ProcessFrames { get; private set; }
    public ActionState(IEnumerable<InputAction> source)
    {
        // The lookup and polling snapshots must describe the same bindings even if
        // the caller subsequently edits its input array.
        _entries = source.ToDictionary(a => a.Name, a => new Entry(a with { Bindings = [.. a.Bindings] }), StringComparer.Ordinal);
        foreach (var spec in DesktopDefaults)
            _entries.TryAdd(spec.Name, new(spec));

        foreach (var entry in _entries.Values)
            foreach (var binding in entry.Spec.Bindings)
            {
                if (binding.Code == 0) continue;
                var button = binding with { Modifiers = 0 };
                if (!_byButton.TryGetValue(button, out var entries)) _byButton.Add(button, entries = []);
                if (entries.Count == 0 || entries[^1] != entry) entries.Add(entry);
            }
    }

    // One keyboard-only table for both event matching and polling. The
    // project-supplied action wins, including an explicitly empty action.
    private static readonly InputAction[] DesktopDefaults =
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
    private static InputAction Keys(string name, params ActionBinding[] bindings) => new(name, .5f, bindings);
    private static ActionBinding Key(Keycode key, int mods = 0) => new(0, (int)key, mods);

    private int _modifiers;
    public void SetModifiers(int value)
    {
        value &= 15;
        if (value == _modifiers) return;
        _modifiers = value;
        Recompute();
    }
    private int Modifier(int key) => ((Godot.Key)key) switch { Godot.Key.Shift => 1, Godot.Key.Ctrl => 2, Godot.Key.Alt => 4, Godot.Key.Meta => 8, _ => 0 };
    public bool KeyPressed(int key) => Modifier(key) is > 0 and var bit ? (_modifiers & bit) != 0 : _held.Contains(new(0, key));
    public bool PhysicalKeyPressed(int key) => Modifier(key) is > 0 and var bit ? (_modifiers & bit) != 0 : _held.Contains(new(1, key));
    public bool Has(string? name) => name is not null && _entries.ContainsKey(name);
    internal bool EventMatches(InputEvent source, string? name, bool exactMatch)
    {
        int modifiers = source is InputEventWithModifiers m
            ? (m.ShiftPressed ? 1 : 0) | (m.CtrlPressed ? 2 : 0) | (m.AltPressed ? 4 : 0) | (m.MetaPressed ? 8 : 0) : 0;
        if (name is null || !_entries.TryGetValue(name, out var entry)) return false;
        var (logical, physical, mouse) = source switch
        {
            InputEventKey key => ((int)key.Keycode, (int)key.PhysicalKeycode, 0),
            InputEventMouseButton button => (0, 0, (int)button.ButtonIndex),
            _ => (0, 0, 0)
        };
        foreach (var binding in entry.Spec.Bindings)
            if (MatchesCode(binding, logical, physical, mouse) &&
                (exactMatch ? binding.Modifiers == modifiers : !source.Pressed || HasModifiers(modifiers, binding.Modifiers)))
                return true;
        return false;
    }

    private static bool HasModifiers(int mods, int required) => (mods & required) == required;
    private static bool MatchesCode(ActionBinding binding, int logical, int physical, int mouse) =>
        binding.Code != 0 && (binding.Kind switch { 0 => binding.Code == logical, 1 => binding.Code == physical, 2 => binding.Code == mouse, _ => false });
    public float Deadzone(string? name) => name is not null && _entries.TryGetValue(name, out var e) ? e.Spec.Deadzone : 0;
    public float Strength(string? name, bool exactMatch = false) =>
        name is not null && _entries.TryGetValue(name, out var e) && (!exactMatch || e.Exact) ? e.Strength : 0;
    public bool Edge(string? name, bool down, bool exactMatch = false) =>
        name is not null && _entries.TryGetValue(name, out var e) && (!exactMatch || e.Exact) &&
        ((InPhysics ? e.Physics : e.Frame) & (down ? 1 : 2)) != 0;

    public void Key(int logical, int physical, bool down)
    {
        if (logical != 0) Set(new(0, logical), down);
        if (physical != 0) Set(new(1, physical), down);
        if (logical != 0) UpdateButton(new(0, logical), logical, physical, 0, down);
        if (physical != 0) UpdateButton(new(1, physical), logical, physical, 0, down);
    }
    public MouseButtonMask MouseMask { get; private set; }
    public bool MousePressed(int button) => (MouseMask & InputEventMouse.MaskFor((MouseButton)button)) != 0;
    public void Mouse(int index, bool down)
    {
        var mask = InputEventMouse.MaskFor((MouseButton)index);
        MouseMask = down ? MouseMask | mask : MouseMask & ~mask;
        Set(new(2, index), down);
        UpdateButton(new(2, index), 0, 0, index, down);
    }
    public void Reset() { _held.Clear(); _modifiers = 0; MouseMask = 0; Recompute(); }
    private void Set(ActionBinding code, bool down) { if (down) _held.Add(code); else _held.Remove(code); }
    private void UpdateButton(ActionBinding button, int logical, int physical, int mouse, bool down)
    {
        if (!_byButton.TryGetValue(button, out var entries)) return;
        foreach (var entry in entries) UpdateAction(entry, logical, physical, mouse, down);
    }

    // Modifier changes and focus loss can affect every currently held binding.
    private void Recompute()
    {
        foreach (var entry in _entries.Values) UpdateAction(entry, 0, 0, 0, false);
    }

    private void UpdateAction(Entry entry, int logical, int physical, int mouse, bool down)
    {
        bool held = false, heldExact = false, eventMatched = false, eventExact = false;
        foreach (var binding in entry.Spec.Bindings)
        {
            bool modifiersMatch = HasModifiers(_modifiers, binding.Modifiers);
            bool exact = _modifiers == binding.Modifiers;
            if (modifiersMatch && _held.Contains(new(binding.Kind, binding.Code)))
            {
                held = true;
                heldExact |= exact;
            }
            if ((!down || modifiersMatch) && MatchesCode(binding, logical, physical, mouse))
            {
                eventMatched = true;
                eventExact |= exact;
            }
        }
        if (eventMatched) entry.Exact = eventExact;
        float current = held ? 1 : 0;
        if (current == entry.Strength) return;
        if (!eventMatched && held) entry.Exact = heldExact;
        byte bit = held ? (byte)1 : (byte)2;
        entry.Strength = current;

        // A fast tap can set both bits. Enqueue just once for each independent clock.
        if (entry.Frame == 0) _frameEdges.Add(entry);
        if (entry.Physics == 0) _physicsEdges.Add(entry);
        entry.Frame |= bit;
        entry.Physics |= bit;
    }

    public void Enter(bool physics)
    {
        InPhysics = physics;
        if (physics) PhysicsFrames++;
        else ProcessFrames++;
    }

    public void Leave()
    {
        if (InPhysics)
        {
            foreach (var entry in _physicsEdges) entry.Physics = 0;
            _physicsEdges.Clear();
        }
        else
        {
            foreach (var entry in _frameEdges) entry.Frame = 0;
            _frameEdges.Clear();
        }
        InPhysics = false;
    }
}
