namespace Godot;

public class BaseButton : Control
{
    public BaseButton() => FocusMode = FocusModeEnum.All;
    public enum ActionModeEnum { Press, Release }
    public enum DrawMode { Normal, Pressed, Hover, Disabled, HoverPressed }
    public bool KeepPressedOutside { get; set; }
    public DrawMode GetDrawMode()
    {
        if (Disabled) return DrawMode.Disabled;
        bool hovered = IsHovered(), latched = ToggleMode && _pressed;
        if (!_momentary) return hovered ? (latched ? DrawMode.HoverPressed : DrawMode.Hover) : (latched ? DrawMode.Pressed : DrawMode.Normal);
        bool inside = !PressedByPointer || hovered || KeepPressedOutside;
        return inside != latched ? DrawMode.Pressed : DrawMode.Normal;
    }
    private bool _disabled, _toggle;
    public bool Disabled
    {
        get => _disabled;
        set
        {
            if (_disabled == value) return;
            bool endPress = value && _momentary;
            _disabled = value;
            if (value)
            {
                Tree?.NotifyGuiBranchUnavailable(this, SceneTree.GuiInterruption.ButtonDisabled);
                _momentary = false; PressedByPointer = false;
            }
            DrawStateChanged();
            // Disabling ends a held press even though it must not activate it.
            if (endPress) ButtonUp?.Invoke();
        }
    }
    public bool ToggleMode { get => _toggle; set { if (_toggle != value) { _toggle = value; DrawStateChanged(); } } }
    protected virtual void DrawStateChanged() => QueueRedraw();
    public ActionModeEnum ActionMode { get; set; } = ActionModeEnum.Release;
    private bool _pressed, _momentary;
    private ButtonGroup? _group;
    public ButtonGroup? ButtonGroup
    {
        get => _group;
        set
        {
            if (_group == value) return;
            _group?.Remove(this); _group = value; _group?.Add(this);
        }
    }
    public bool ButtonPressed
    {
        get => ToggleMode ? _pressed : _momentary;
        set
        {
            if (!ToggleMode || _pressed == value) return;
            _pressed = value; DrawStateChanged();
            if (value) _group?.Select(this);
            EmitToggled();
        }
    }
    private void EmitToggled() { if (!Disabled) { _Toggled(_pressed); Toggled?.Invoke(_pressed); } }
    public bool IsPressed() => ButtonPressed;
    public void SetPressedNoSignal(bool pressed) { if (ToggleMode && _pressed != pressed) { _pressed = pressed; DrawStateChanged(); } }
    public new static class SignalName
    {
        public const string Pressed = "pressed", MouseEntered = Control.SignalName.MouseEntered, MouseExited = Control.SignalName.MouseExited;
    }
    protected override bool DispatchGeneratedSignal(string name, object?[] args)
    {
        if (name == SignalName.Pressed && args.Length == 0) { Pressed?.Invoke(); return true; }
        return base.DispatchGeneratedSignal(name, args);
    }
    public event Action? ButtonDown, ButtonUp, Pressed;
    public event Action<bool>? Toggled;
    public virtual void _Pressed() { }
    public virtual void _Toggled(bool toggledOn) { }
    protected bool PressedByPointer { get; private set; }
    public void EmitDown(bool pointer = false)
    {
        if (Disabled) return;
        PressedByPointer = pointer; _momentary = true; DrawStateChanged();
        ButtonDown?.Invoke(); if (_momentary && ActionMode == ActionModeEnum.Press) EmitPressed();
    }
    public void EmitUp(bool activate)
    {
        if (!_momentary) return;
        if (!Disabled && activate && ActionMode == ActionModeEnum.Release) EmitPressed();
        if (!_momentary) return; // Pressed may synchronously disable and end this press.
        _momentary = false; DrawStateChanged();
        if (!Disabled) ButtonUp?.Invoke();
    }
    internal void CancelPointerPress()
    {
        if (!_momentary || !PressedByPointer) return;
        PressedByPointer = false; _momentary = false; DrawStateChanged();
    }
    public void Press() { PressedByPointer = false; EmitPressed(); }
    public void EmitPressed()
    {
        if (Disabled) return;
        if (ToggleMode)
        {
            _pressed = _group is { AllowUnpress: false } || !_pressed; DrawStateChanged();
            _group?.Select(this);
            EmitToggled();
        }
        _Pressed(); Pressed?.Invoke();
    }
}

public class CheckButton : Button { public CheckButton() { ToggleMode = true; Alignment = HorizontalAlignment.Left; } }
public class CheckBox : Button { public CheckBox() { ToggleMode = true; Alignment = HorizontalAlignment.Left; } }
