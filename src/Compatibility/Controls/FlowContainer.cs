namespace Godot;

public class HFlowContainer:Container
{
    public enum AlignmentMode { Begin,Center,End }
    private AlignmentMode _alignment;
    internal float MeasuredHeight;
    internal static long WrapRevision;
    public int HSeparation=>FindThemeConstant("h_separation")??4;
    public int VSeparation=>FindThemeConstant("v_separation")??4;
    public AlignmentMode Alignment {get=>_alignment;set{_alignment=value;InvalidateLayout();}}
    public int GetLineCount()=>_lineCount;
    private int _lineCount;
    internal void UpdateWrap(float height,int lines)
    {
        _lineCount=lines;
        if(MeasuredHeight==height)return;
        MeasuredHeight=height;WrapRevision++;InvalidateLayout();
    }
}
