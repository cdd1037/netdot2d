using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Godot;

/// <summary>Styled text and inline texture runs for the 2D, left-to-right text profile.</summary>
public partial class RichTextLabel:Control
{
    internal override bool ClipsBuiltInDrawing=>true;
    private string _text="";
    private readonly List<(int Start,int End,Color? Color)> _literalRuns=[];
    private readonly Stack<Color> _programColors=new();
    private HorizontalAlignment _horizontal;
    public HorizontalAlignment HorizontalAlignment
    {get=>_horizontal;set{if(_horizontal!=value){_horizontal=value;Changed();}}}
    private bool _bbcode,_fit,_scroll=true,_follow;
    private float _scrollY;
    private readonly VScrollBar _scrollbar=new()
    {
        Name="RichTextScroll",Visible=false,Step=0,ManagedByOwner=true,
        FocusMode=FocusModeEnum.None
    };
    private bool _syncingScroll;
    public VScrollBar GetVScrollBar(){GetDocument();return _scrollbar;}
    public bool Threaded
    {get=>false;set{if(value)throw new NotSupportedException("parallel rich text layout is unsupported");}}

    private int _visibleCharacters=-1;
    private TextServer.AutowrapMode _wrap=TextServer.AutowrapMode.WordSmart;
    private Document? _document;
    private long _themeRevision=-1;
    private Vector2 _layoutArea;
    private TextFit _fontFit=new(false);
    private int _captionFontSize=16;
    internal int CaptionFontSize
    {
        get=>_captionFontSize;
        set{if(_captionFontSize!=value){_captionFontSize=value;_document=null;InvalidateLayout();QueueRedraw();}}
    }
    private Font? _layoutFont;

    private bool _selectable,_selecting;
    private int _anchor,_active;
    public bool SelectionEnabled
    {
        get=>_selectable;
        set
        {
            if(value==_selectable)return;
            _selectable=value;
            FocusMode=value?FocusModeEnum.All:FocusModeEnum.None;
            if(!value){Deselect();_selecting=false;}
        }
    }
    public RichTextLabel()
    {
        Resized+=()=>GetDocument();
        FocusExited+=()=>{_selecting=false;Deselect();};
        AddChild(_scrollbar,@internal:InternalMode.Back);
        _scrollbar.ValueChanged+=value=>
        {
            if(_syncingScroll)return;
            _scrollY=(float)value;_follow=false;QueueRedraw();
        };
    }

    public string GetSelectedText()
    {
        if(!_selectable||_anchor==_active)return "";
        var plain=GetParsedText();
        int a=TextElements.ScalarOffset(plain,Math.Min(_anchor,_active)),b=TextElements.ScalarOffset(plain,Math.Max(_anchor,_active));
        return plain[a..b];
    }
    public void SelectAll(){if(_selectable){_anchor=0;_active=GetTotalCharacterCount();QueueRedraw();}}
    public void Deselect(){if(_anchor!=_active){_anchor=_active;QueueRedraw();}}
    public string Text
    {
        get=>_text;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            bool changed=_text!=value||_literalRuns.Count>0;
            _text=value;_literalRuns.Clear();_programColors.Clear();
            if(changed)Changed();
        }
    }
    public void Clear()=>Text="";
    public void AppendText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if(text.Length==0)return;
        _text+=text;Changed();
    }
    public void AddText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if(text.Length==0)return;
        int start=_text.Length;
        _text+=text;
        Color? color=_programColors.TryPeek(out var tint)?tint:null;
        if(_literalRuns.Count>0&&_literalRuns[^1] is var previous&&previous.End==start&&previous.Color==color)
            _literalRuns[^1]=(previous.Start,_text.Length,color);
        else _literalRuns.Add((start,_text.Length,color));
        Changed();
    }
    public void PushColor(Color color)=>_programColors.Push(color);
    public void Pop(){if(_programColors.Count>0)_programColors.Pop();}
    public void Newline()=>AddText("\n");
    public void ScrollToLine(int line)
    {
        var doc=GetDocument();
        if(!_scroll||line<0||line>=doc.Lines.Count)return;
        _follow=false;
        _scrollbar.Value=Math.Clamp(doc.Lines[line].Y,0,ScrollLimit(doc));
        _scrollY=(float)_scrollbar.Value;
        QueueRedraw();
    }
    public bool BbcodeEnabled {get=>_bbcode;set{if(_bbcode!=value){_bbcode=value;Changed();}}}
    public bool FitContent {get=>_fit;set{if(_fit!=value){_fit=value;Changed();}}}
    public bool ScrollActive {get=>_scroll;set{if(_scroll!=value){_scroll=value;_scrollY=0;QueueRedraw();}}}
    public bool ScrollFollowing {get=>_follow;set{_follow=value;QueueRedraw();}}
    public TextServer.AutowrapMode AutowrapMode {get=>_wrap;set{if(_wrap!=value){_wrap=value;Changed();}}}
    public TextServer.VisibleCharactersBehavior VisibleCharactersBehavior {get;set;}=TextServer.VisibleCharactersBehavior.CharsBeforeShaping;
    public int VisibleCharacters {get=>_visibleCharacters;set{_visibleCharacters=value;QueueRedraw();}}
    public bool ResizeFontToFit {get=>_fontFit.Enabled;set=>SetFontFit(_fontFit with {Enabled=value});}
    public int MinimumFontSize {get=>_fontFit.Minimum;set=>SetFontFit(_fontFit with {Minimum=value});}
    public int MaximumFontSize {get=>_fontFit.Maximum;set=>SetFontFit(_fontFit with {Maximum=value});}
    public int GetRenderedFontSize()=>GetDocument().FontSize;
    private void SetFontFit(TextFit value)
    {
        if(_fontFit==value)return;
        _fontFit=value;_document=null;InvalidateLayout();QueueRedraw();
    }
    private (Vector2 Offset,Vector2 Size) TextArea
    {
        get
        {
            var (offset,insets)=TextFit.InsetsOf(this);
            return (offset,new(Math.Max(0,Size.X-insets.X),Math.Max(0,Size.Y-insets.Y)));
        }
    }
    private void Changed(){_document=null;_anchor=_active=0;_selecting=false;InvalidateLayout();QueueRedraw();}
    internal override Vector2 Intrinsic
    {
        get
        {
            float width=_fit&&_wrap==TextServer.AutowrapMode.Off?GetContentWidth():0;
            float height=_fontFit.Enabled?(FindThemeFont("normal_font")?.GetHeight(_fontFit.Lower)??_fontFit.Lower):
                _fit?GetContentHeight():0;
            return TextFit.InsetsOf(this).Insets+new Vector2(width,height);
        }
    }
    public string GetParsedText()=>GetDocument().Plain;
    public int GetTotalCharacterCount()=>GetDocument().Characters;
    public int GetLineCount()=>GetDocument().Lines.Count;
    public int GetContentWidth()=>(int)MathF.Ceiling(GetDocument().Width);
    public int GetContentHeight()=>(int)MathF.Ceiling(GetDocument().Height);
    public float GetLineOffset(int line)=>GetDocument().Lines[line].Y;
    public float GetParagraphOffset(int paragraph)
    {
        var doc=GetDocument();
        return (uint)paragraph<(uint)doc.ParagraphStarts.Count?doc.Lines[doc.ParagraphStarts[paragraph]].Y:0;
    }
    public int GetLineHeight(int line)=>(int)MathF.Ceiling(GetDocument().Lines[line].Advance);
    public Vector2I GetLineRange(int line)
    {
        var doc=GetDocument();
        if((uint)line>=(uint)doc.Lines.Count)return default;
        var item=doc.Lines[line];
        // Godot removes the terminal paragraph's sentinel from every visual-line range
        // in that paragraph. Keep the public range consistent with paragraph pagination.
        int end=line>=doc.LastParagraphStart&&line<doc.Lines.Count-1?Math.Max(item.Start,item.End-1):item.End;
        return new(item.Start,end);
    }
    public override void _GuiInput(InputEvent input)
    {
        if(_selectable)
        {
            if(input is InputEventKey {Pressed:true} key&&(key.CtrlPressed||key.MetaPressed)&&!key.AltPressed)
            {
                if(key.Keycode==Key.A){SelectAll();AcceptEvent();return;}
                if(key.Keycode==Key.C)
                {
                    string text=GetSelectedText();
                    if(text.Length>0)DisplayServer.ClipboardSet(text);
                    AcceptEvent();return;
                }
            }
            if(input is InputEventMouseButton {ButtonIndex:MouseButton.Left} button)
            {
                if(button.Pressed)
                {
                    _selecting=true;
                    int at=FindTextPosition(button.Position);
                    if(!button.ShiftPressed)_anchor=at;
                    _active=at;
                    GrabFocus();
                }
                else if(_selecting){_active=FindTextPosition(button.Position);_selecting=false;}
                QueueRedraw();AcceptEvent();return;
            }
            if(input is InputEventMouseMotion motion&&_selecting)
            {
                if((motion.ButtonMask&MouseButtonMask.Left)==0)_selecting=false;
                else _active=FindTextPosition(motion.Position);
                QueueRedraw();AcceptEvent();return;
            }
        }

        if(!_scroll||input is not InputEventMouseButton {Pressed:true} wheel||wheel.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown))return;
        float before=_scrollY;
        var doc=GetDocument();
        float limit=ScrollLimit(doc);
        _scrollY=Math.Clamp((_follow?limit:_scrollY)+
            (wheel.ButtonIndex==MouseButton.WheelUp?-1:1)*(float)wheel.Factor*32,0,limit);
        _follow=false;SyncScrollbar(doc);
        if(before!=_scrollY){QueueRedraw();AcceptEvent();}
    }

    private float ScrollLimit(Document doc)=>Math.Max(0,doc.Height-TextArea.Size.Y);
    private float ScrollFor(Document doc)=>!_scroll?0:_follow?ScrollLimit(doc):Math.Clamp(_scrollY,0,ScrollLimit(doc));
    private static float TextWidth(Run run,Font font,int count)=>run.Image is not null?
        (count>0?run.Size.X:0):font.GetStringSize(run.Text[..TextElements.ScalarOffset(run.Text,count)],fontSize:run.Style.Size).X;
    private int FindTextPosition(Vector2 at)
    {
        var doc=GetDocument();
        if(doc.Font is not {} font)return 0;
        at-=TextArea.Offset;
        float y=at.Y+ScrollFor(doc);
        if(y<0)return 0;
        if(y>=doc.Height)return doc.Characters;
        var line=doc.Lines.FirstOrDefault(l=>y<l.Y+l.Advance)??doc.Lines[^1];
        int offset=line.Start;
        at.X-=LineOrigin(line,TextArea.Size.X);
        foreach(var run in line.Runs)
        {
            if(at.X<run.X)return offset;
            if(at.X<=run.X+TextWidth(run,font,run.Count))
            {
                if(run.Image is not null)return offset+(at.X-run.X>=run.Size.X*.5f?1:0);
                int[] ends=StringInfo.ParseCombiningCharacters(run.Text);
                int limit=ends.Length,lo=0,hi=limit;
                float WidthAt(int end)=>font.GetStringSize(run.Text[..(end==limit?run.Text.Length:ends[end])],fontSize:run.Style.Size).X;
                float x=at.X-run.X;
                while(lo<hi)
                {
                    int mid=(lo+hi)/2;
                    if(x<(WidthAt(mid)+WidthAt(mid+1))*.5f)hi=mid;
                    else lo=mid+1;
                }
                int chars=lo==limit?run.Text.Length:ends[lo];
                return offset+TextElements.CountScalars(run.Text.AsSpan(0,chars));
            }
            offset+=run.Count;
        }
        return offset;
    }

    private readonly record struct Style(int Size,Color Color,int Outline,Color OutlineColor);
    private sealed record Run(string Text,Texture2D? Image,Vector2 Size,Style Style,int Count,float X);
    private sealed record Line(List<Run> Runs,int Start,int End,float Width,float Y,float Ascent,float Height,float Advance,HorizontalAlignment Alignment);
    private static float LineOrigin(Line line,float width)=>line.Alignment switch
    {
        HorizontalAlignment.Center=>MathF.Floor((width-line.Width)/2),
        HorizontalAlignment.Right=>width-line.Width,
        _=>0
    };
    private sealed record Document(Font? Font,List<Line> Lines,string Plain,int Characters,float Width,float Height,int LastParagraphStart,List<int> ParagraphStarts,int FontSize);
    [GeneratedRegex(@"\G\[img(?<opts>[^\]]*)\](?<path>[^\[]+)\[/img\]",RegexOptions.CultureInvariant)]
    private static partial Regex ImageTag();
    [GeneratedRegex(@"(?:^|\s)(?<name>width|height)=(?<pixels>\d+)",RegexOptions.CultureInvariant)]
    private static partial Regex ImageSize();

    private Document GetDocument()
    {
        var font=FindThemeFont("normal_font");
        var area=TextArea.Size;
        var key=new Vector2(_wrap==TextServer.AutowrapMode.Off?0:area.X,_fontFit.Enabled?area.Y:0);
        if(_document is {} cached&&_themeRevision==Godot.Theme.VisualRevision&&_layoutArea==key&&_layoutFont==font)
        {SyncScrollbar(cached);return cached;}
        if(_text.Length>32768)throw new InvalidDataException("rich text exceeds 32,768 UTF-16 units");
        int themeSize=Math.Clamp(FindThemeFontSize("normal_font_size")??CaptionFontSize,6,128);
        float limit=_wrap==TextServer.AutowrapMode.Off||area.X<=0?float.PositiveInfinity:area.X;
        // Godot's rich text fit compares the shaped document's height. An unwrapped
        // line can still extend beyond the right edge, unlike a plain Label.
        var doc=_fontFit.Select(themeSize,size=>LayoutDocument(font,limit,themeSize,size),trial=>trial.Height<=area.Y);
        _themeRevision=Godot.Theme.VisualRevision;_layoutArea=key;_layoutFont=font;
        _document=doc;
        SyncScrollbar(doc);
        return doc;
    }

    private Document LayoutDocument(Font? font,float limit,int themeSize,int defaultSize)
    {
        var style=new Style(defaultSize,FindThemeColor("default_color")??Colors.White,
            Math.Clamp(GetThemeConstant("outline_size"),0,32),FindThemeColor("font_outline_color")??Colors.Transparent);
        int separation=FindThemeConstant("line_separation")??0;
        var scopes=new Stack<(string Key,Style Style,HorizontalAlignment Alignment)>();
        var alignment=_horizontal;
        var paragraphAlignment=alignment;
        var lines=new List<Line>();List<Run> runs=[];
        var paragraphs=new List<int>{0};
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
            lines.Add(new(runs,start,index,width,y,ascent,height,advance,paragraphAlignment));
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
        int literalIndex=0;
        Style previousStyle=default;
        bool literal=false;
        for(int i=0;i<_text.Length;)
        {
            if(literal&&i>=_literalRuns[literalIndex].End)
            {
                Flush();style=previousStyle;literal=false;literalIndex++;
            }
            if(literalIndex<_literalRuns.Count&&i==_literalRuns[literalIndex].Start)
            {
                Flush();previousStyle=style;literal=true;
                if(_literalRuns[literalIndex].Color is {} tint)style=style with {Color=tint};
            }
            char c=_text[i];
            if(c is '\r' or '\n')
            {
                Flush();if(c=='\r'&&i+1<_text.Length&&_text[i+1]=='\n')i++;
                plain.Append('\n');index++;Finish();lastParagraphStart=lines.Count;paragraphs.Add(lastParagraphStart);paragraphAlignment=alignment;i++;continue;
            }
            if(_bbcode&&!literal&&c=='['&&_text.IndexOf(']',i+1) is >0 and var end&&
                (literalIndex>=_literalRuns.Count||end<_literalRuns[literalIndex].Start))
            {
                string tag=_text[(i+1)..end];
                if(tag is "lb" or "rb"){pending.Append(tag=="lb"?'[':']');i=end+1;continue;}
                if(tag=="img"||tag.StartsWith("img ",StringComparison.Ordinal))
                {
                    var match=ImageTag().Match(_text,i);
                    if(match.Success&&(literalIndex>=_literalRuns.Count||i+match.Length<=_literalRuns[literalIndex].Start))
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
                if(tag=="wave"||tag.StartsWith("wave ",StringComparison.Ordinal))
                {Flush();scopes.Push(("wave",style,alignment));i=end+1;continue;}
                if(tag is "left" or "center" or "right")
                {
                    Flush();
                    if(runs.Count>0){Finish();lastParagraphStart=lines.Count;paragraphs.Add(lastParagraphStart);}
                    scopes.Push((tag,style,alignment));
                    paragraphAlignment=alignment=tag switch
                    {
                        "center"=>HorizontalAlignment.Center,
                        "right"=>HorizontalAlignment.Right,
                        _=>HorizontalAlignment.Left
                    };
                    i=end+1;continue;
                }
                if(tag.StartsWith('/')&&scopes.TryPeek(out var scope)&&scope.Key==tag[1..])
                {Flush();var restore=scopes.Pop();style=restore.Style;alignment=restore.Alignment;i=end+1;continue;}
                int eq=tag.IndexOf('=');
                if(eq>0&&TryStyle(tag[..eq],tag[(eq+1)..],style,out var next))
                {
                    Flush();scopes.Push((tag[..eq],style,alignment));
                    if(_fontFit.Enabled&&tag[..eq]=="font_size"&&next.Size!=defaultSize)
                        next=next with {Size=Math.Clamp(next.Size*defaultSize/themeSize,6,128)};
                    style=next;i=end+1;continue;
                }
            }
            pending.Append(c);i++;
        }
        Flush();Finish();
        float height=lines[^1].Y+lines[^1].Height;
        return new(font,lines,plain.ToString(),index,maxWidth,height,lastParagraphStart,paragraphs,defaultSize);
    }

    private void SyncScrollbar(Document doc)
    {
        if(_syncingScroll)return;
        _syncingScroll=true;
        try
        {
            float width=Math.Min(Size.X,_scrollbar.Thickness);
            _scrollbar.Place(new(Size.X-width,0,width,Size.Y));
            float height=TextArea.Size.Y;
            _scrollbar.Page=height;
            _scrollbar.MaxValue=_scroll?doc.Height:height;
            _scrollbar.SetValueNoSignal(ScrollFor(doc));
            _scrollbar.Visible=_scroll&&height>0&&doc.Height>height;
            _scrollY=(float)_scrollbar.Value;
        }
        finally {_syncingScroll=false;}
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
        if(FindStyleBox("normal") is {} background)DrawStyleBox(background,new(default,Size));
        var doc=GetDocument();
        if(doc.Font is not {} font)return;
        float scroll=ScrollFor(doc);
        var (offset,area)=TextArea;
        int from=_selectable?Math.Min(_anchor,_active):0,to=_selectable?Math.Max(_anchor,_active):0;
        var highlight=FindThemeColor("selection_color")??new Color(.2f,.44f,.68f,.8f);
        var selectedInk=FindThemeColor("font_selected_color")??Colors.Transparent;
        var shadow=FindThemeColor("font_shadow_color")??Colors.Transparent;
        var shadowOffset=new Vector2(GetThemeConstant("shadow_offset_x"),GetThemeConstant("shadow_offset_y"));
        foreach(var line in doc.Lines)
        {
            float atY=line.Y-scroll;
            if(atY>=area.Y&&area.Y>0)break;
            int remaining=Math.Max(0,(_visibleCharacters<0?int.MaxValue:_visibleCharacters)-line.Start);
            if(atY+line.Height<=0)continue;
            int position=line.Start;
            float origin=offset.X+LineOrigin(line,area.X);
            atY+=offset.Y;
            foreach(var run in line.Runs)
            {
                if(remaining<=0)break;
                int start=Math.Clamp(from-position,0,Math.Min(run.Count,remaining));
                int end=Math.Clamp(to-position,0,Math.Min(run.Count,remaining));
                Rect2 selection=default;
                if(end>start)
                {
                    float left=TextWidth(run,font,start),right=TextWidth(run,font,end);
                    selection=new(origin+run.X+left,atY,right-left,line.Height);
                    DrawRect(selection,highlight);
                }
                position+=run.Count;
                var baseline=new Vector2(origin+run.X,atY+line.Ascent);var style=run.Style;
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
                    if(selectedInk.A<=0||end<=start)
                        DrawString(font,baseline,text,fontSize:style.Size,modulate:style.Color);
                    else if(start==0&&end==Math.Min(run.Count,remaining))
                        DrawString(font,baseline,text,fontSize:style.Size,modulate:selectedInk);
                    else
                        TextElements.DrawSelectedLine(this,font,baseline,text,-1,style.Size,style.Color,selectedInk,
                            new(offset.X,atY,area.X,line.Height),selection);
                }
                remaining-=run.Count;
            }
        }
    }
}
