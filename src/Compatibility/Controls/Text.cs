namespace Godot;
public enum HorizontalAlignment { Left,Center,Right,Fill }
public enum VerticalAlignment { Top,Center,Bottom,Fill }
public static class TextServer
{
    public enum VisibleCharactersBehavior { CharsBeforeShaping,CharsAfterShaping,GlyphsAuto,GlyphsLtr,GlyphsRtl }
    public enum AutowrapMode { Off,Arbitrary,Word,WordSmart }
    public enum OverrunBehavior { NoTrimming,TrimChar,TrimWord,TrimEllipsis,TrimWordEllipsis,TrimEllipsisForce,TrimWordEllipsisForce }
}
public class Label : Control
{
    internal override bool ClipsBuiltInDrawing=>ClipText;
    private string _text="";
    private LabelSettings? _settings;
    private TextServer.AutowrapMode _wrap;
    private bool _clipText;
    private TextServer.OverrunBehavior _overrun;
    private int _maxLines=-1;
    public bool ClipText {get=>_clipText;set{if(_clipText!=value){_clipText=value;InvalidateLayout();}}}
    public TextServer.OverrunBehavior TextOverrunBehavior {get=>_overrun;set{if(_overrun!=value){_overrun=value;InvalidateLayout();}}}
    public int MaxLinesVisible {get=>_maxLines;set{if(_maxLines!=value){_maxLines=value;InvalidateLayout();}}}
    public string Text {get=>_text;set{if(_text!=value){_text=value;InvalidateLayout();}}}
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public LabelSettings LabelSettings {get=>_settings!;set{if(_settings!=value){_settings=value;InvalidateLayout();}}}
    public Func<Vector2>? TextMinimum {get;set;}
    internal override Vector2 Intrinsic=>TextMinimum?.Invoke()??default;
    public HorizontalAlignment HorizontalAlignment {get;set;}
    public VerticalAlignment VerticalAlignment {get;set;}
    public TextServer.AutowrapMode AutowrapMode {get=>_wrap;set{if(_wrap!=value){_wrap=value;InvalidateLayout();}}}
    public Func<int>? LineCount {get;set;}
    public int GetLineCount()=>LineCount?.Invoke()??1;
}


public abstract class Font(string path):Resource(path)
{
    public abstract float GetAscent(int fontSize=16);
    public abstract float GetDescent(int fontSize=16);
    public float GetHeight(int fontSize=16)=>GetAscent(fontSize)+GetDescent(fontSize);
    protected abstract float Measure(string text,int fontSize,float width);
    public Vector2 GetStringSize(string text,HorizontalAlignment alignment=HorizontalAlignment.Left,float width=-1,int fontSize=16)
    {
        ValidateLine(text,alignment,width,fontSize);
        return text.Length==0?Vector2.Zero:new(MathF.Ceiling(Measure(text,fontSize,width)),MathF.Ceiling(GetHeight(fontSize)));
    }
    public Vector2 GetMultilineStringSize(string text,HorizontalAlignment alignment=HorizontalAlignment.Left,float width=-1,int fontSize=16,
        int maxLines=-1)
    {
        ArgumentNullException.ThrowIfNull(text);
        ValidateLine("",alignment,width,fontSize);
        if(text.Length>32768)throw new ArgumentOutOfRangeException(nameof(text));
        float widest=0;
        int lines=0;
        foreach(string row in text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n').Split('\n'))
        {
            if(maxLines>=0&&lines>=maxLines)break;
            if(row.Length==0){lines++;continue;}
            var starts=System.Globalization.StringInfo.ParseCombiningCharacters(row);
            for(int at=0;at<starts.Length&&(maxLines<0||lines<maxLines);)
            {
                int stop=at+1,breakBefore=0;
                while(stop<starts.Length)
                {
                    int length=starts[stop+1<starts.Length?stop+1:stop]-starts[at];
                    if(stop+1==starts.Length)length=row.Length-starts[at];
                    if(length>4096)break;
                    string probe=row.Substring(starts[at],length);
                    if(width>0&&Measure(probe,fontSize,-1)>width)break;
                    if(char.IsWhiteSpace(row[starts[stop-1]]))breakBefore=stop;
                    stop++;
                }
                if(stop<starts.Length&&breakBefore>at)stop=breakBefore;
                int end=stop==starts.Length?row.Length:starts[stop];
                string line=row[starts[at]..end];
                widest=MathF.Max(widest,MathF.Ceiling(Measure(line,fontSize,-1)));
                lines++;
                at=stop;
            }
        }
        return new(widest,MathF.Ceiling(lines*GetHeight(fontSize)));
    }
    internal static void ValidateLine(string text,HorizontalAlignment alignment,float width,int size)
    {
        ArgumentNullException.ThrowIfNull(text);
        if(size is <6 or >128||!float.IsFinite(width)||width>8192||text.Length>4096)
            throw new ArgumentOutOfRangeException(nameof(text),"text exceeds the canvas font profile");
        if(alignment is <HorizontalAlignment.Left or >HorizontalAlignment.Right||text.Contains('\n')||text.Contains('\r'))
            throw new NotSupportedException("only one horizontal line, with left/center/right alignment, is supported");
    }
}
public sealed class FontFile(string path,Func<int,(float Ascent,float Descent)> metrics,Func<string,int,float,float> measure):Font(path)
{
    public override float GetAscent(int fontSize=16)=>metrics(fontSize).Ascent;
    public override float GetDescent(int fontSize=16)=>metrics(fontSize).Descent;
    protected override float Measure(string text,int fontSize,float width)=>measure(text,fontSize,width);
}
public sealed class FontVariation(string path,Font baseFont):Font(path)
{
    private Font _baseFont=baseFont;
    public Font BaseFont
    {
        get=>_baseFont;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            for(Font check=value;;)
            {
                if(ReferenceEquals(check,this))throw new ArgumentException("A font variation cannot wrap itself.",nameof(value));
                if(check is not FontVariation wrapper)break;
                check=wrapper.BaseFont;
            }
            _baseFont=value;
        }
    }
    public override float GetAscent(int fontSize=16)=>BaseFont.GetAscent(fontSize);
    public override float GetDescent(int fontSize=16)=>BaseFont.GetDescent(fontSize);
    protected override float Measure(string text,int fontSize,float width)=>BaseFont.GetStringSize(text,width:width,fontSize:fontSize).X;
}
