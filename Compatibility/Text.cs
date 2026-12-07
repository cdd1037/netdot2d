namespace Godot;
public enum HorizontalAlignment { Left,Center,Right,Fill }
public enum VerticalAlignment { Top,Center,Bottom,Fill }
public static class TextServer
{
    public enum AutowrapMode { Off,Arbitrary,Word,WordSmart }
}
public class Label : Control
{
    public string Text {get;set;}="";
    public HorizontalAlignment HorizontalAlignment {get;set;}
    public VerticalAlignment VerticalAlignment {get;set;}
    public TextServer.AutowrapMode AutowrapMode {get;set;}
    public Func<int>? LineCount {get;set;}
    public int GetLineCount()=>LineCount?.Invoke()??1;
}
