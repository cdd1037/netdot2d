using System.Globalization;

namespace Godot;

/// <summary>One styled run of left-to-right text, wrapped on grapheme or word boundaries.</summary>
public sealed class TextParagraph:GodotObject,IDisposable
{
    private Font? _font;
    private string _text="";
    private int _fontSize=16;
    public HorizontalAlignment Alignment {get;set;}
    public float Width {get;set;}=-1;
    public TextServer.OverrunBehavior TextOverrunBehavior {get;set;}
    public TextServer.LineBreakFlag BreakFlags {get;set;}=
        TextServer.LineBreakFlag.Mandatory|TextServer.LineBreakFlag.WordBound;
    public bool AddString(string text,Font font,int fontSize=16,string language="")
    {
        if(_font is not null&&(_font!=font||_fontSize!=fontSize))
            throw new NotSupportedException("mixed fonts and sizes in a TextParagraph");
        if(text.Length+_text.Length>32768)throw new ArgumentOutOfRangeException(nameof(text));
        Font.ValidateLine("",Alignment,Width,fontSize);
        _font=font;_fontSize=fontSize;_text+=text;return true;
    }

    public Vector2 GetSize()
    {
        if(_font is not {} font)return default;
        var lines=Lines(font);
        float width=0;
        foreach(string line in lines)width=MathF.Max(width,font.GetStringSize(line,fontSize:_fontSize).X);
        return new(width,font.GetHeight(_fontSize)*lines.Count);
    }

    public void Draw(Rid canvas,Vector2 position,Color? color=null)
    {
        if(_font is not {} font)return;
        var target=canvas.RequireCanvas();
        var lines=Lines(font);
        DrawLines(target,font,position+new Vector2(0,font.GetAscent(_fontSize)),lines,Alignment,Width,_fontSize,color);
    }

    private List<string> Lines(Font font)
    {
        var result=Wrap(_text,font,_fontSize,Width,BreakFlags);
        if(Width>0&&TextOverrunBehavior!=TextServer.OverrunBehavior.NoTrimming)
            for(int i=0;i<result.Count;i++)result[i]=CaptionFit.Trim(font,result[i],_fontSize,Width,TextOverrunBehavior);
        return result;
    }

    internal static void DrawLines(CanvasItem target,Font font,Vector2 baseline,IEnumerable<string> lines,
        HorizontalAlignment alignment,float width,int size,Color? color)
    {
        float step=font.GetHeight(size);
        foreach(string line in lines)
        {
            target.DrawString(font,baseline,line,alignment,width,size,color);
            baseline.Y+=step;
        }
    }

    internal static List<string> Wrap(string text,Font font,int size,float width,TextServer.LineBreakFlag flags)
    {
        var result=new List<string>();
        bool words=flags.HasFlag(TextServer.LineBreakFlag.WordBound),clusters=flags.HasFlag(TextServer.LineBreakFlag.GraphemeBound);
        bool adaptive=flags.HasFlag(TextServer.LineBreakFlag.Adaptive);
        foreach(string row in text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n').Split('\n'))
        {
            if(row.Length==0||width<=0||!words&&!clusters){result.Add(row);continue;}
            var starts=StringInfo.ParseCombiningCharacters(row);
            for(int at=0;at<starts.Length;)
            {
                int stop=at+1,lastBreak=at;
                while(stop<starts.Length)
                {
                    int end=stop+1==starts.Length?row.Length:starts[stop+1];
                    if(end-starts[at]>4096||font.GetStringSize(row[starts[at]..end],fontSize:size).X>width)break;
                    if(char.IsWhiteSpace(row[starts[stop-1]])||row[starts[stop-1]]>=0x3000)lastBreak=stop;
                    stop++;
                }
                if(words&&stop<starts.Length)
                {
                    if(lastBreak>at)stop=lastBreak;
                    else if(!adaptive&&!clusters)
                        while(stop<starts.Length&&!char.IsWhiteSpace(row[starts[stop-1]])&&row[starts[stop-1]]<0x3000)stop++;
                }
                int lineEnd=stop==starts.Length?row.Length:starts[stop];
                var line=row[starts[at]..lineEnd];
                result.Add(stop==starts.Length?line:line.TrimEnd());
                at=stop;
                while(at<starts.Length&&char.IsWhiteSpace(row[starts[at]]))at++;
            }
        }
        return result;
    }
    public void Dispose(){_font=null;_text="";}
}

/// <summary>A single styled line with optional width-constrained trimming.</summary>
public sealed class TextLine:GodotObject,IDisposable
{
    private readonly TextParagraph _paragraph=new(){BreakFlags=0};
    public float Width {get=>_paragraph.Width;set=>_paragraph.Width=value;}
    public TextServer.OverrunBehavior TextOverrunBehavior
        {get=>_paragraph.TextOverrunBehavior;set=>_paragraph.TextOverrunBehavior=value;}
    public bool AddString(string text,Font font,int fontSize=16,string language="")=>
        _paragraph.AddString(text.Replace('\r',' ').Replace('\n',' '),font,fontSize,language);
    public Vector2 GetSize()=>_paragraph.GetSize();
    public void Draw(Rid canvas,Vector2 position,Color? color=null)=>_paragraph.Draw(canvas,position,color);
    public void Dispose()=>_paragraph.Dispose();
}
