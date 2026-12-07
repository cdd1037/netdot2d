namespace Godot;

public sealed class ButtonGroup:GodotObject
{
    private readonly List<BaseButton> _buttons=[];
    public bool AllowUnpress {get;set;}
    public event Action<BaseButton>? Pressed;
    internal void Add(BaseButton button)=>_buttons.Add(button);
    internal void Remove(BaseButton button)=>_buttons.Remove(button);
    public BaseButton[] GetButtons()
    {
        _buttons.RemoveAll(b=>b.IsFreed);
        return _buttons.ToArray();
    }
    public BaseButton? GetPressedButton()=>GetButtons().FirstOrDefault(b=>b.ButtonPressed);
    internal void Select(BaseButton button)
    {
        foreach(var other in GetButtons())
            if(other!=button&&other.ButtonGroup==this)other.ButtonPressed=false;
        Pressed?.Invoke(button);
    }
}
