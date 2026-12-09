namespace Godot;

public abstract class BoxContainer(bool vertical):Container
{
    public bool Vertical {get;}=vertical;
    public enum AlignmentMode { Begin,Center,End }
    private AlignmentMode _alignment;
    public AlignmentMode Alignment
    {
        get=>_alignment;
        set{if(_alignment!=value){_alignment=value;InvalidateLayout();}}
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
