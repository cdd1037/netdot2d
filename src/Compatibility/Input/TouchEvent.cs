namespace Godot;

// Managed event payloads used by shared desktop/mobile game code.
// The SDL desktop profile does not synthesize touch from the mouse.
public sealed class InputEventScreenTouch : InputEvent
{
    public int Index {get;set;}
    public Vector2 Position {get;set;}
    public bool Canceled {get;set;}
}
public sealed class InputEventScreenDrag : InputEventWithModifiers
{
    public int Index {get;set;}
    public Vector2 Position {get;set;}
    public Vector2 Relative {get;set;}
}
