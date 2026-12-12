namespace Godot;

public abstract class BoxContainer(bool vertical):Container
{
    public bool Vertical {get;}=vertical;
    public Control AddSpacer(bool begin)
    {
        var spacer=new Control{MouseFilter=MouseFilterEnum.Ignore};
        if(Vertical)spacer.SizeFlagsVertical=SizeFlags.ExpandFill;
        else spacer.SizeFlagsHorizontal=SizeFlags.ExpandFill;
        AddChild(spacer);
        if(begin)MoveChild(spacer,0);
        return spacer;
    }
    public enum AlignmentMode { Begin,Center,End }
    private AlignmentMode _alignment;
    public AlignmentMode Alignment
    {
        get=>_alignment;
        set{if(_alignment!=value){_alignment=value;InvalidateLayout();}}
    }
    private bool _reverseSort;
    public bool ReverseSort
    {
        get=>_reverseSort;
        set{if(_reverseSort!=value){_reverseSort=value;InvalidateLayout();}}
    }
    private int _separation=4;
    public int Separation
    {
        get=>FindThemeConstant("separation")??_separation;
        set{if(_separation!=value){_separation=value;InvalidateLayout();}}
    }
}
public class HBoxContainer():BoxContainer(false);
public class VBoxContainer():BoxContainer(true);
