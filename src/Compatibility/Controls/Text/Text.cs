namespace Godot;
public enum HorizontalAlignment { Left,Center,Right,Fill }
public enum VerticalAlignment { Top,Center,Bottom,Fill }
public static class TextServer
{
    public enum VisibleCharactersBehavior { CharsBeforeShaping,CharsAfterShaping,GlyphsAuto,GlyphsLtr,GlyphsRtl }
    [Flags] public enum LineBreakFlag { None=0,Mandatory=1,WordBound=2,GraphemeBound=4,Adaptive=8 }
    public enum AutowrapMode { Off,Arbitrary,Word,WordSmart }
    public enum SubpixelPositioning { Disabled,Auto,OneHalf,OneQuarter }
    public enum OverrunBehavior { NoTrimming,TrimChar,TrimWord,TrimEllipsis,TrimWordEllipsis,TrimEllipsisForce,TrimWordEllipsisForce }
}
public class Label : Control
{
    public Label(){VerticalFlags=(int)SizeFlags.ShrinkCenter;}
    internal override bool ClipsBuiltInDrawing=>ClipText;
    private string _text="";
    private LabelSettings? _settings;
    private TextServer.AutowrapMode _wrap;
    private bool _clipText;
    private TextServer.OverrunBehavior _overrun;
    private int _maxLines=-1;
    private TextFit _fontFit=new(false);
    internal TextFit FontFit=>_fontFit;
    internal Func<int>? RenderedFontSize {get;set;}
    public bool ResizeFontToFit {get=>_fontFit.Enabled;set=>SetFontFit(_fontFit with {Enabled=value});}
    public int MinimumFontSize {get=>_fontFit.Minimum;set=>SetFontFit(_fontFit with {Minimum=value});}
    public int MaximumFontSize {get=>_fontFit.Maximum;set=>SetFontFit(_fontFit with {Maximum=value});}
    public int GetRenderedFontSize()=>RenderedFontSize?.Invoke()??(_settings?.FontSize??GetThemeFontSize("font_size"));
    private void SetFontFit(TextFit value)
    {
        if(_fontFit==value)return;
        _fontFit=value;InvalidateLayout();QueueRedraw();
    }
    public bool ClipText {get=>_clipText;set{if(_clipText!=value){_clipText=value;InvalidateLayout();}}}
    public TextServer.OverrunBehavior TextOverrunBehavior {get=>_overrun;set{if(_overrun!=value){_overrun=value;InvalidateLayout();}}}
    public int MaxLinesVisible {get=>_maxLines;set{if(_maxLines!=value){_maxLines=value;InvalidateLayout();}}}
    public string Text {get=>_text;set{if(_text!=value){_text=value;InvalidateLayout();}}}
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public LabelSettings LabelSettings {get=>_settings!;set{if(_settings!=value){_settings=value;InvalidateLayout();}}}
    public Func<Vector2>? TextMinimum {get;set;}
    internal StyleBox? NormalStyle=>FindStyleBox("normal");
    internal (Vector2 Offset,Vector2 Insets) StyleInsets=>
        NormalStyle is {} box?(box.GetOffset(),box.GetMinimumSize()):default;
    internal override Vector2 Intrinsic=>(TextMinimum?.Invoke()??default)+StyleInsets.Insets;
    public HorizontalAlignment HorizontalAlignment {get;set;}
    public VerticalAlignment VerticalAlignment {get;set;}
    public TextServer.AutowrapMode AutowrapMode {get=>_wrap;set{if(_wrap!=value){_wrap=value;InvalidateLayout();}}}
    public Func<int>? LineCount {get;set;}
    public int GetLineCount()=>LineCount?.Invoke()??1;
}


public abstract class Font(string path):Resource(path)
{
    public virtual bool HasChar(long @char)=>false;
    public abstract float GetAscent(int fontSize=16);
    public abstract float GetDescent(int fontSize=16);
    public float GetHeight(int fontSize=16)=>GetAscent(fontSize)+GetDescent(fontSize);
    protected abstract float Measure(string text,int fontSize,float width);
    public Vector2 GetStringSize(string text,HorizontalAlignment alignment=HorizontalAlignment.Left,float width=-1,int fontSize=16)
    {
        ValidateLine(text,alignment,width,fontSize);
        return text.Length==0?Vector2.Zero:new(MathF.Ceiling(Measure(text,fontSize,width)),MathF.Ceiling(GetHeight(fontSize)));
    }
    public void DrawString(Rid canvas,Vector2 pos,string text,HorizontalAlignment alignment=HorizontalAlignment.Left,
        float width=-1,int fontSize=16,Color? modulate=null)=>
        canvas.RequireCanvas().DrawString(this,pos,text,alignment,width,fontSize,modulate);
    public Vector2 GetMultilineStringSize(string text,HorizontalAlignment alignment=HorizontalAlignment.Left,float width=-1,int fontSize=16,
        int maxLines=-1,TextServer.LineBreakFlag brkFlags=TextServer.LineBreakFlag.Mandatory|
            TextServer.LineBreakFlag.WordBound|TextServer.LineBreakFlag.Adaptive)
    {
        ArgumentNullException.ThrowIfNull(text);
        ValidateLine("",alignment,width,fontSize);
        if(text.Length>32768)throw new ArgumentOutOfRangeException(nameof(text));
        var rows=TextParagraph.Wrap(text,this,fontSize,width,brkFlags);
        int lines=maxLines<0?rows.Count:Math.Min(rows.Count,maxLines);
        float widest=0;
        for(int i=0;i<lines;i++)widest=MathF.Max(widest,MathF.Ceiling(Measure(rows[i],fontSize,-1)));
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
    internal Func<uint,bool>? CharacterExists {get;init;}
    public override bool HasChar(long @char)=>@char is >=0 and <=0x10ffff and not (>=0xd800 and <=0xdfff)
        &&!Disposed&&CharacterExists?.Invoke((uint)@char)==true;
    private bool _allowSystemFallback=true;
    public bool AllowSystemFallback
    {
        get=>_allowSystemFallback;
        set{if(_allowSystemFallback!=value){_allowSystemFallback=value;Theme.Invalidate();}}
    }
    public override float GetAscent(int fontSize=16)=>metrics(fontSize).Ascent;
    public override float GetDescent(int fontSize=16)=>metrics(fontSize).Descent;
    protected override float Measure(string text,int fontSize,float width)=>measure(text,fontSize,width);
}
public sealed class FontVariation(string path,Font baseFont):Font(path)
{
    public FontVariation():this("",new SystemFont()){}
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
            if(!ReferenceEquals(_baseFont,value)){_baseFont=value;Theme.Invalidate();}
        }
    }
    private float _embolden;
    public float VariationEmbolden
    {
        get=>_embolden;
        set
        {
            if(!float.IsFinite(value)||Math.Abs(value)>8)throw new ArgumentOutOfRangeException(nameof(value));
            if(_embolden!=value){_embolden=value;Theme.Invalidate();}
        }
    }
    public override bool HasChar(long @char)=>!Disposed&&BaseFont.HasChar(@char);
    public override float GetAscent(int fontSize=16)=>BaseFont.GetAscent(fontSize);
    public override float GetDescent(int fontSize=16)=>BaseFont.GetDescent(fontSize);
    internal static Func<FontVariation,string,int,float,float>? MeasureBackend {get;set;}
    protected override float Measure(string text,int fontSize,float width)=>
        MeasureBackend?.Invoke(this,text,fontSize,width)??BaseFont.GetStringSize(text,width:width,fontSize:fontSize).X;
}
