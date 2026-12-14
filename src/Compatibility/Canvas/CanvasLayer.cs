namespace Godot;

public class CanvasLayer : Node
{
    private bool _visible=true;
    private int _layer=1;
    public int Layer
    {
        get=>_layer;
        set{if(_layer!=value){_layer=value;Tree?.Changed();}}
    }
    public bool Visible
    {
        get=>_visible;
        set
        {
            if(_visible==value)return;
            _visible=value;
            if(!value)Tree?.NotifyGuiBranchUnavailable(this);
            if(_visible!=value)return;
            VisibilityChanged?.Invoke();
            foreach(var child in Children)
                if(child is CanvasItem item&&item.Parent==this&&item.IsInsideTree())item.SetParentVisible(Visible);
        }
    }
    public event Action? VisibilityChanged;
    public void Show()=>Visible=true;
    public void Hide()=>Visible=false;
}
