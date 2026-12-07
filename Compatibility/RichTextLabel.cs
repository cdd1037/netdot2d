using System.Text;
using System.Text.RegularExpressions;

namespace Godot;

/// <summary>Styled text and inline texture runs for the 2D, left-to-right text profile.</summary>
public partial class RichTextLabel:Control
{
    private string _text="";
    private bool _bbcode,_fit,_scroll=true,_follow;
    private float _scrollY;
    private int _visibleCharacters=-1;
    private TextServer.AutowrapMode _wrap=TextServer.AutowrapMode.WordSmart;
    private Document? _document;
    private long _themeRevision=-1;
    private float _layoutWidth=-1;
    private Font? _layoutFont;

    public string Text {get=>_text;set{ArgumentNullException.ThrowIfNull(value);if(_text!=value){_text=value;Changed();}}}
    public bool BbcodeEnabled {get=>_bbcode;set{if(_bbcode!=value){_bbcode=value;Changed();}}}
    public bool FitContent {get=>_fit;set{if(_fit!=value){_fit=value;Changed();}}}
    public bool ScrollActive {get=>_scroll;set{if(_scroll!=value){_scroll=value;_scrollY=0;QueueRedraw();}}}
    public bool ScrollFollowing {get=>_follow;set{_follow=value;QueueRedraw();}}
    public TextServer.AutowrapMode AutowrapMode {get=>_wrap;set{if(_wrap!=value){_wrap=value;Changed();}}}
    public TextServer.VisibleCharactersBehavior VisibleCharactersBehavior {get;set;}=TextServer.VisibleCharactersBehavior.CharsBeforeShaping;
    public int VisibleCharacters {get=>_visibleCharacters;set{_visibleCharacters=value;QueueRedraw();}}
    private void Changed(){_document=null;InvalidateLayout();QueueRedraw();}
    internal override Vector2 Intrinsic=>_fit?new(_wrap==TextServer.AutowrapMode.Off?GetContentWidth():0,GetContentHeight()):default;
    public string GetParsedText()=>GetDocument().Plain;
    public int GetTotalCharacterCount()=>GetDocument().Characters;
    public int GetLineCount()=>GetDocument().Lines.Count;
    public int GetContentWidth()=>(int)MathF.Ceiling(GetDocument().Width);
    public int GetContentHeight()=>(int)MathF.Ceiling(GetDocument().Height);
    public float GetLineOffset(int line)=>GetDocument().Lines[line].Y;
    public int GetLineHeight(int line)=>(int)MathF.Ceiling(GetDocument().Lines[line].Advance);
    public Vector2I GetLineRange(int line)
    {
        var doc=GetDocument();
        if((uint)line>=(uint)doc.Lines.Count)return default;
        var item=doc.Lines[line];
        // Godot removes the terminal paragraph's sentinel from every visual-line range
        // in that paragraph. Match the public range used by San9's paginator.
        int end=line>=doc.LastParagraphStart&&line<doc.Lines.Count-1?Math.Max(item.Start,item.End-1):item.End;
        return new(item.Start,end);
    }
    public override void _GuiInput(InputEvent input)
    {
        if(!_scroll||input is not InputEventMouseButton {Pressed:true} wheel||wheel.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown))return;
        float before=_scrollY;
        _scrollY=Math.Clamp((_follow?MathF.Max(0,GetContentHeight()-Size.Y):_scrollY)+
            (wheel.ButtonIndex==MouseButton.WheelUp?-1:1)*(float)wheel.Factor*32,0,MathF.Max(0,GetContentHeight()-Size.Y));
        _follow=false;
        if(before!=_scrollY){QueueRedraw();AcceptEvent();}
    }

    private readonly record struct Style(int Size,Color Color,int Outline,Color OutlineColor);
    private sealed record Run(string Text,Texture2D? Image,Vector2 Size,Style Style,int Count,float X);
    private sealed record Line(List<Run> Runs,int Start,int End,float Width,float Y,float Ascent,float Height,float Advance);
    private sealed record Document(Font? Font,List<Line> Lines,string Plain,int Characters,float Width,float Height,int LastParagraphStart);
    [GeneratedRegex(@"\G\[img(?<opts>[^\]]*)\](?<path>[^\[]+)\[/img\]",RegexOptions.CultureInvariant)]
    private static partial Regex ImageTag();
    [GeneratedRegex(@"(?:^|\s)(?<name>width|height)=(?<pixels>\d+)",RegexOptions.CultureInvariant)]
    private static partial Regex ImageSize();

    private Document GetDocument()
    {
        var font=FindThemeFont("normal_font");
        float limit=_wrap==TextServer.AutowrapMode.Off||Size.X<=0?float.PositiveInfinity:Size.X;
        if(_document is {} cached&&_themeRevision==Godot.Theme.VisualRevision&&_layoutWidth==limit&&_layoutFont==font)return cached;
        if(_text.Length>32768)throw new InvalidDataException("rich text exceeds 32,768 UTF-16 units");
        _themeRevision=Godot.Theme.VisualRevision;_layoutWidth=limit;_layoutFont=font;
        int defaultSize=Math.Clamp(GetThemeFontSize("normal_font_size"),6,128);
        var style=new Style(defaultSize,FindThemeColor("default_color")??Colors.White,
            Math.Clamp(GetThemeConstant("outline_size"),0,32),FindThemeColor("font_outline_color")??Colors.Transparent);
        int separation=FindThemeConstant("line_separation")??0;
        var scopes=new Stack<(string Key,Style Style)>();
        var lines=new List<Line>();List<Run> runs=[];
        var plain=new StringBuilder();var pending=new StringBuilder();
        int index=0,start=0,lastParagraphStart=0;
        float width=0,maxWidth=0,y=0;
        float Ascent(Style s)=>font?.GetAscent(s.Size)??s.Size;
        float Descent(Style s)=>font?.GetDescent(s.Size)??0;
        float Measure(string text,Style s)=>font?.GetStringSize(text,fontSize:s.Size).X??0;

        void Finish()
        {
            var ascent=Ascent(style);var descent=Descent(style);
            foreach(var run in runs)
            {
                float up=Ascent(run.Style),down=Descent(run.Style);
                if(run.Image is not null)
                {
                    float middle=(up-down)/2;
                    up=run.Size.Y/2+middle;down=run.Size.Y-up;
                }
                ascent=MathF.Max(ascent,up);descent=MathF.Max(descent,down);
            }
            float height=ascent+descent,advance=MathF.Max(1,height+separation);
            lines.Add(new(runs,start,index,width,y,ascent,height,advance));
            y+=advance;maxWidth=MathF.Max(maxWidth,width);width=0;start=index;runs=[];
        }
        void AddRun(string text,int count,Texture2D? image=null,Vector2 size=default)
        {
            var previous=runs.Count>0?runs[^1]:null;
            bool merge=image is null&&previous is {Image:null}&&previous.Style==style&&previous.Text.Length+text.Length<=4096;
            string combined=merge?previous!.Text+text:text;
            float writeAt=merge?previous!.X:width;
            float nextWidth=writeAt+(image is null?Measure(combined,style):size.X);
            if(width>0&&nextWidth>limit)
            {
                Finish();merge=false;combined=text;writeAt=0;
                nextWidth=image is null?Measure(text,style):size.X;
            }
            if(nextWidth>limit&&count>1&&image is null&&_wrap==TextServer.AutowrapMode.WordSmart)
            {
                foreach(var rune in text.EnumerateRunes())AddRun(rune.ToString(),1);
                return;
            }
            if(merge){runs.RemoveAt(runs.Count-1);count+=previous!.Count;}
            runs.Add(new(combined,image,size,style,count,writeAt));
            width=nextWidth;index+=merge?count-previous!.Count:count;
        }
        void Flush()
        {
            if(pending.Length==0)return;
            string text=pending.ToString();pending.Clear();
            plain.Append(text);
            if(float.IsPositiveInfinity(limit))
            {
                var runes=text.EnumerateRunes();int n=0;var chunk=new StringBuilder();
                foreach(var rune in runes)
                {
                    if(chunk.Length+rune.Utf16SequenceLength>4096){AddRun(chunk.ToString(),n);chunk.Clear();n=0;}
                    chunk.Append(rune.ToString());n++;
                }
                if(n>0)AddRun(chunk.ToString(),n);
                return;
            }
            var word=new StringBuilder();int count=0;
            foreach(var rune in text.EnumerateRunes())
            {
                bool single=_wrap==TextServer.AutowrapMode.Arbitrary||!rune.IsAscii||Rune.IsWhiteSpace(rune);
                if(single||word.Length==4096){if(count>0)AddRun(word.ToString(),count);word.Clear();count=0;}
                if(single)AddRun(rune.ToString(),1);
                else{word.Append(rune.ToString());count++;}
            }
            if(count>0)AddRun(word.ToString(),count);
        }
        for(int i=0;i<_text.Length;)
        {
            char c=_text[i];
            if(c is '\r' or '\n')
            {
                Flush();if(c=='\r'&&i+1<_text.Length&&_text[i+1]=='\n')i++;
                plain.Append('\n');index++;Finish();lastParagraphStart=lines.Count;i++;continue;
            }
            if(_bbcode&&c=='['&&_text.IndexOf(']',i+1) is >0 and var end)
            {
                string tag=_text[(i+1)..end];
                if(tag is "lb" or "rb"){pending.Append(tag=="lb"?'[':']');i=end+1;continue;}
                if(tag=="img"||tag.StartsWith("img ",StringComparison.Ordinal))
                {
                    var match=ImageTag().Match(_text,i);
                    if(match.Success)
                    {
                        Flush();
                        if(GD.Load<Texture2D>(match.Groups["path"].Value) is {} image)
                        {
                            var size=image.GetSize();float iw=0,ih=0;
                            foreach(Match option in ImageSize().Matches(match.Groups["opts"].Value))
                                if(float.TryParse(option.Groups["pixels"].Value,out float v)&&v is >0 and <=4096)
                                {if(option.Groups["name"].Value=="width")iw=v;else ih=v;}
                            if(iw==0)iw=ih>0?size.X*ih/size.Y:size.X;
                            if(ih==0)ih=iw>0?size.Y*iw/size.X:size.Y;
                            AddRun("",1,image,new(iw,ih));plain.Append(' ');
                        }
                        i+=match.Length;continue;
                    }
                }
                if(tag.StartsWith('/')&&scopes.TryPeek(out var scope)&&scope.Key==tag[1..])
                {Flush();style=scopes.Pop().Style;i=end+1;continue;}
                int eq=tag.IndexOf('=');
                if(eq>0&&TryStyle(tag[..eq],tag[(eq+1)..],style,out var next))
                {Flush();scopes.Push((tag[..eq],style));style=next;i=end+1;continue;}
            }
            pending.Append(c);i++;
        }
        Flush();Finish();
        float height=lines[^1].Y+lines[^1].Height;
        return _document=new(font,lines,plain.ToString(),index,maxWidth,height,lastParagraphStart);
    }

    private static bool TryStyle(string key,string value,Style style,out Style result)
    {
        result=style;
        if(key=="font_size"&&int.TryParse(value,out int size)&&size is >=6 and <=128){result=style with {Size=size};return true;}
        if(key=="outline_size"&&int.TryParse(value,out int outline)&&outline is >=0 and <=32){result=style with {Outline=outline};return true;}
        if(key is not ("color" or "outline_color"))return false;
        try
        {
            Color color=value.ToLowerInvariant() switch
            {
                "red"=>Colors.Red,"green"=>Colors.Green,"blue"=>Colors.Blue,"white"=>Colors.White,"black"=>Colors.Black,
                "yellow"=>new Color(1,1,0),"transparent"=>Colors.Transparent,_=>new Color(value)
            };
            result=key=="color"?style with {Color=color}:style with {OutlineColor=color};return true;
        }
        catch(FormatException){return false;}
    }

    internal override void DrawBuiltIn()
    {
        var doc=GetDocument();
        if(doc.Font is not {} font)return;
        float scroll=_scroll?Math.Clamp(_follow?doc.Height-Size.Y:_scrollY,0,MathF.Max(0,doc.Height-Size.Y)):0;
        var shadow=FindThemeColor("font_shadow_color")??Colors.Transparent;
        var shadowOffset=new Vector2(GetThemeConstant("shadow_offset_x"),GetThemeConstant("shadow_offset_y"));
        foreach(var line in doc.Lines)
        {
            float atY=line.Y-scroll;
            if(atY>=Size.Y&&Size.Y>0)break;
            int remaining=Math.Max(0,(_visibleCharacters<0?int.MaxValue:_visibleCharacters)-line.Start);
            if(atY+line.Height<=0)continue;
            foreach(var run in line.Runs)
            {
                if(remaining<=0)break;
                var baseline=new Vector2(run.X,atY+line.Ascent);var style=run.Style;
                if(run.Image is {} image)
                {
                    float up=(run.Size.Y+font.GetAscent(style.Size)-font.GetDescent(style.Size))/2;
                    DrawTextureRect(image,new(baseline-new Vector2(0,up),run.Size),false);
                }
                else
                {
                    string text=run.Text;
                    if(remaining<run.Count)text=string.Concat(text.EnumerateRunes().Take(remaining).Select(r=>r.ToString()));
                    if(shadow.A>0)DrawString(font,baseline+shadowOffset,text,fontSize:style.Size,modulate:shadow);
                    if(style.Outline>0&&style.OutlineColor.A>0)
                        DrawStringOutline(font,baseline,text,fontSize:style.Size,size:style.Outline,modulate:style.OutlineColor);
                    DrawString(font,baseline,text,fontSize:style.Size,modulate:style.Color);
                }
                remaining-=run.Count;
            }
        }
    }
}
