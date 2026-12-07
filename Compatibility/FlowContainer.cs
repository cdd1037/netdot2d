namespace Godot;

public class HFlowContainer:Container
{
    public enum AlignmentMode { Begin,Center,End }
    private int _h=4,_v=4;
    private AlignmentMode _alignment;
    internal float MeasuredHeight;
    internal static long WrapRevision;
    public int HSeparation=>_h;
    public int VSeparation=>_v;
    public AlignmentMode Alignment {get=>_alignment;set{_alignment=value;InvalidateLayout();}}
    public int GetLineCount()=>_lineCount;
    private int _lineCount;
    public void AddThemeConstantOverride(StringName name,int value)
    {
        switch(name.Value)
        {
            case "h_separation":_h=value;break;
            case "v_separation":_v=value;break;
            default:throw new NotSupportedException($"Unknown flow separation: {name}");
        }
        InvalidateLayout();
    }
    internal void UpdateWrap(float height,int lines)
    {
        _lineCount=lines;
        if(MeasuredHeight==height)return;
        MeasuredHeight=height;WrapRevision++;InvalidateLayout();
    }
}
