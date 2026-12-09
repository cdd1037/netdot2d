namespace Godot;

public class CanvasLayer : Node
{
    private bool _visible=true;
    public int Layer {get;set;}
    public bool Visible
    {
        get=>_visible;
        set
        {
            if(_visible==value)return;
            _visible=value;VisibilityChanged?.Invoke();
            foreach(var child in Children)
                if(child is CanvasItem item&&item.Parent==this&&item.IsInsideTree())item.SetParentVisible(Visible);
        }
    }
    public event Action? VisibilityChanged;
    public void Show()=>Visible=true;
    public void Hide()=>Visible=false;
}
