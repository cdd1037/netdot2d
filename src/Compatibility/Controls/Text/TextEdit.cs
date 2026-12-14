namespace Godot;

public class TextEdit:Control,ITextInputControl
{
    internal override bool ClipsBuiltInDrawing=>true;
    public enum LineWrappingMode { None,Boundary }
    private string _text="",_placeholder="";
    private int _caret,_anchor,_top;
    private float _horizontal,_goalX=float.NaN;
    private bool _editable=true,_dragging,_signalPending;
    private LineWrappingMode _wrap;
    private TextPreedit _preedit;
    public bool HasPreedit=>_preedit.Active;
    public void SetPreedit(string text,int start,int length)
    {
        var next=TextPreedit.Create(text,start,length);
        if(next!=_preedit){_preedit=next;QueueRedraw();}
    }
    public Rect2 PreeditCaret()
    {
        var font=FindThemeFont();var rows=Rows(font);
        int at=HasPreedit?Math.Min(_caret,_anchor):_caret;
        int row=Locate(rows,at);
        float h=RowHeight(font);
        var content=ContentBox();
        float x=content.Position.X+Width(font,rows[row].Start,at)-_horizontal;
        if(HasPreedit&&font is not null)x+=_preedit.CursorWidth(font,FontSize);
        return new(Math.Clamp(x,content.Position.X,content.End.X),
            Math.Clamp(content.Position.Y+(row-_top)*h,content.Position.Y,content.End.Y),CaretWidth,h);
    }
    private record struct Span(int Start,int End);
    private record struct Edit(int Start,string Removed,string Added,int Caret,int Anchor);
    private readonly Stack<Edit> _undo=[],_redo=[];
    private int _historyChars;
    private List<Span>? _lines,_rows;
    private float _wrapWidth=-1;
    private Font? _cachedFont;
    private int _cachedFontSize;

    public TextEdit()
    {
        FocusMode=FocusModeEnum.All;
        FocusEntered+=QueueRedraw;FocusExited+=()=>{_preedit=default;_dragging=false;QueueRedraw();};
        VisibilityChanged+=()=>{if(!IsVisibleInTree())_dragging=false;};
    }
    public string Text
    {
        get=>_text;
        set
        {
            _preedit=default;_text=Normalize(value);_caret=_anchor=_top=0;_horizontal=0;_goalX=float.NaN;
            _undo.Clear();_redo.Clear();_historyChars=0;InvalidateRows();TextSet?.Invoke();
        }
    }
    public string PlaceholderText {get=>_placeholder;set{_placeholder=Normalize(value);QueueRedraw();}}
    public bool Editable {get=>_editable;set{if(_editable!=value){_editable=value;InvalidateLayout();QueueRedraw();}}}
    public LineWrappingMode WrapMode {get=>_wrap;set{if(_wrap!=value){_wrap=value;_horizontal=0;InvalidateRows();}}}
    public event Action? TextChanged,TextSet;
    public int GetLineCount()=>Lines().Count;
    public string GetLine(int line)
    {
        if((uint)line>=(uint)Lines().Count)return "";
        var span=Lines()[line];return _text[span.Start..span.End];
    }
    public int GetCaretLine()=>Locate(Lines(),_caret);
    public int GetCaretColumn()
    {
        var lines=Lines();int start=lines[Locate(lines,_caret)].Start;
        return TextElements.CountScalars(_text.AsSpan(start,_caret-start));
    }
    public void SetCaretLine(int line,bool adjustViewport=true,bool canBeHidden=true,int wrapIndex=0,int caretIndex=0)
    {
        SetCaret(ToIndex(line,GetCaretColumn()),false,adjustViewport);
    }
    public void SetCaretColumn(int column,bool adjustViewport=true,int caretIndex=0)=>SetCaret(ToIndex(GetCaretLine(),column),false,adjustViewport);
    public bool HasSelection(int caretIndex=-1)=>_caret!=_anchor;
    public string GetSelectedText(int caretIndex=-1)=>_text[Math.Min(_caret,_anchor)..Math.Max(_caret,_anchor)];
    public void SelectAll(){_anchor=0;SetCaret(_text.Length,true);}
    public void Deselect(int caretIndex=-1){_anchor=_caret;QueueRedraw();}
    public void Select(int fromLine,int fromColumn,int toLine,int toColumn,int caretIndex=0)
    {
        _anchor=ToIndex(fromLine,fromColumn);SetCaret(ToIndex(toLine,toColumn),true);
    }
    public void InsertTextAtCaret(string text,int caretIndex=-1)=>ReplaceSelection(Normalize(text));
    public void CommitText(string text)
    {
        if(!Editable)return;
        if(HasPreedit){_preedit=default;QueueRedraw();}
        if(text.Length>0)ReplaceSelection(Normalize(text));
    }
    private int FontSize=>Math.Clamp(GetThemeFontSize("font_size"),6,128);
    private StyleBox? ContentStyle=>FindStyleBox(Editable?"normal":"read_only");
    private Rect2 ContentBox()
    {
        var style=ContentStyle;
        var start=style?.GetOffset()??new Vector2(4,4);
        var margins=style?.GetMinimumSize()??new Vector2(8,8);
        return new(start,new Vector2(MathF.Max(0,Size.X-margins.X),MathF.Max(0,Size.Y-margins.Y)));
    }
    private float ContentWidth=>MathF.Max(1,ContentBox().Size.X);
    private float ContentHeight=>ContentBox().Size.Y;
    private int CaretWidth=>Math.Max(1,FindThemeConstant("caret_width")??1);
    private static string Normalize(string? s)=>(s??"").Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n').Replace("\0","");
    private int ToIndex(int line,int column)
    {
        var lines=Lines();
        var span=lines[Math.Clamp(line,0,lines.Count-1)];
        return span.Start+TextElements.ScalarOffset(_text.AsSpan(span.Start,span.End-span.Start),column);
    }
    private void InvalidateRows(){_lines=null;_rows=null;QueueRedraw();}
    private List<Span> Lines()
    {
        if(_lines is {} cached)return cached;
        List<Span> lines=[];int start=0;
        for(int i=0;i<_text.Length;i++)if(_text[i]=='\n'){lines.Add(new(start,i));start=i+1;}
        lines.Add(new(start,_text.Length));return _lines=lines;
    }
    private List<Span> Rows(Font? font)
    {
        if(_wrap==LineWrappingMode.None)return Lines();
        float width=ContentWidth;int size=FontSize;
        if(_rows is {} cached&&_wrapWidth==width&&font==_cachedFont&&_cachedFontSize==size)return cached;
        _wrapWidth=width;_cachedFont=font;_cachedFontSize=size;
        var rows=new List<Span>();
        foreach(var line in Lines())
        {
            int from=line.Start;
            if(from==line.End){rows.Add(line);continue;}
            while(from<line.End)
            {
                int at=from,wordBreak=from;
                while(at<line.End)
                {
                    int next=Next(at,line.End);
                    if(next-from>1024||at>from&&Width(font,from,next)>width)break;
                    if(char.IsWhiteSpace(_text[at]))wordBreak=next;
                    at=next;
                }
                if(at==from)at=Next(from,line.End);
                else if(at<line.End&&wordBreak>from)at=wordBreak;
                rows.Add(new(from,at));from=at;
            }
        }
        return _rows=rows;
    }
    private int Next(int from,int end)=>TextElements.NextGrapheme(_text,from,end);
    private int Previous(int from)
    {
        if(from<=0)return 0;
        if(_text[from-1]=='\n')return from-1;
        var lines=Lines();
        int start=lines[Locate(lines,from)].Start;
        if(start>=from)return from-1;
        var prefix=_text.AsSpan(start,from-start);
        return start+TextElements.GraphemeBoundary(prefix,prefix.Length,false);
    }
    private static int Locate(List<Span> lines,int offset)
    {
        int lo=0,hi=lines.Count;
        while(lo+1<hi){int mid=(lo+hi)/2;if(lines[mid].Start<=offset)lo=mid;else hi=mid;}
        return lo;
    }
    private float RowHeight(Font? font)=>MathF.Max(1,MathF.Ceiling(font?.GetHeight(FontSize)??FontSize)+Math.Max(0,GetThemeConstant("line_spacing")));
    private float Width(Font? font,int from,int to)
    {
        if(from>=to)return 0;
        if(font is null)return (to-from)*FontSize*.6f;
        float sum=0;
        while(from<to)
        {
            int end=Math.Min(from+768,to);
            if(end<to&&char.IsLowSurrogate(_text[end]))end--;
            sum+=font.GetStringSize(_text[from..end].Replace("\t","    "),fontSize:FontSize).X;from=end;
        }
        return sum;
    }
    private int OffsetAt(Font? font,Span row,float x)
    {
        if(x<=0)return row.Start;
        // A common JSON line can be long. Skip well before the visible window in chunks.
        int from=row.Start;
        while(row.End-from>768)
        {
            int end=from+768;if(char.IsLowSurrogate(_text[end]))end--;
            float chunk=Width(font,from,end);
            if(chunk>=x)break;
            x-=chunk;from=end;
        }
        float previous=0;int at=from;
        while(at<row.End)
        {
            int next=Next(at,row.End);float width=Width(font,from,next);
            if(x<(previous+width)/2)return at;
            previous=width;at=next;
        }
        return row.End;
    }
    private void SetCaret(int index,bool extend,bool adjust=true,bool keepGoal=false)
    {
        _caret=Math.Clamp(index,0,_text.Length);
        if(!extend)_anchor=_caret;
        if(!keepGoal)_goalX=float.NaN;
        if(adjust)ShowCaret();
        QueueRedraw();
    }
    private void ShowCaret()
    {
        var font=FindThemeFont();var rows=Rows(font);
        int row=Locate(rows,_caret),visible=Math.Max(1,(int)(ContentHeight/RowHeight(font)));
        if(row<_top)_top=row;else if(row>=_top+visible)_top=row-visible+1;
        if(_wrap==LineWrappingMode.None)
        {
            float x=Width(font,rows[row].Start,_caret);
            _horizontal=Math.Clamp(_horizontal,MathF.Min(x,MathF.Max(0,x-ContentWidth+CaretWidth)),x);
        }
    }

    private void ReplaceSelection(string value)
    {
        int from=Math.Min(_caret,_anchor),to=Math.Max(_caret,_anchor);
        Replace(from,to,value);
    }
    private void Replace(int from,int to,string value)
    {
        string removed=_text[from..to];
        if(removed==value){SetCaret(from+value.Length,false);return;}
        var edit=new Edit(from,removed,value,_caret,_anchor);
        int cost=removed.Length+value.Length;
        if(_undo.Count>=48||_historyChars+cost>2_000_000){_undo.Clear();_historyChars=0;}
        if(cost<=2_000_000){_undo.Push(edit);_historyChars+=cost;}
        _redo.Clear();
        Rewrite(from,to,value,from+value.Length,from+value.Length);
    }
    private void Rewrite(int from,int to,string value,int caret,int anchor)
    {
        _text=string.Concat(_text.AsSpan(0,from),value,_text.AsSpan(to));_caret=caret;_anchor=anchor;
        _goalX=float.NaN;InvalidateRows();ShowCaret();
        if(_signalPending)return;
        if(GetTree() is not {} tree){TextChanged?.Invoke();return;}
        _signalPending=true;
        tree.Defer(()=>{_signalPending=false;if(IsInsideTree()&&!IsFreed)TextChanged?.Invoke();});
    }
    public void Undo()
    {
        if(!Editable||!_undo.TryPop(out var edit))return;
        _historyChars-=edit.Removed.Length+edit.Added.Length;_redo.Push(edit);
        Rewrite(edit.Start,edit.Start+edit.Added.Length,edit.Removed,edit.Caret,edit.Anchor);
    }
    public void Redo()
    {
        if(!Editable||!_redo.TryPop(out var edit))return;
        _historyChars+=edit.Removed.Length+edit.Added.Length;_undo.Push(edit);
        int caret=edit.Start+edit.Added.Length;
        Rewrite(edit.Start,edit.Start+edit.Removed.Length,edit.Added,caret,caret);
    }
    internal override void CancelPointerGesture()=>_dragging=false;
    public override void _GuiInput(InputEvent input)
    {
        if(input is InputEventKey key&&EditKey(key)){AcceptEvent();return;}
        if(input is InputEventMouseButton {ButtonIndex:MouseButton.Left} button)
        {
            _dragging=button.Pressed;
            if(button.Pressed)SetCaret(Pointer(button.Position),button.ShiftPressed);
            AcceptEvent();
        }
        else if(input is InputEventMouseMotion move&&_dragging)
        {
            if((move.ButtonMask&MouseButtonMask.Left)==0){_dragging=false;return;}
            SetCaret(Pointer(move.Position),true);AcceptEvent();
        }
        else if(input is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.WheelUp or MouseButton.WheelDown} wheel)
        {
            int previous=_top;
            _top=Math.Clamp(_top+(wheel.ButtonIndex==MouseButton.WheelDown?3:-3),0,Math.Max(0,Rows(FindThemeFont()).Count-1));
            if(previous!=_top){QueueRedraw();AcceptEvent();}
        }
    }
    private int Pointer(Vector2 point)
    {
        var font=FindThemeFont();var rows=Rows(font);
        var local=point-ContentBox().Position;
        int row=Math.Clamp(_top+(int)MathF.Floor(local.Y/RowHeight(font)),0,rows.Count-1);
        return OffsetAt(font,rows[row],local.X+_horizontal);
    }
    public bool EditKey(InputEventKey key)
    {
        if(!key.Pressed||key.AltPressed)return false;
        bool cmd=key.CtrlPressed||key.MetaPressed;
        if(cmd)
        {
            switch(key.Keycode)
            {
                case Key.A: SelectAll();return true;
                case Key.C: if(HasSelection())DisplayServer.ClipboardSet(GetSelectedText());return true;
                case Key.X:
                    if(HasSelection()){DisplayServer.ClipboardSet(GetSelectedText());if(Editable)ReplaceSelection("");}
                    return true;
                case Key.V: if(Editable&&DisplayServer.ClipboardGet() is {Length:>0} pasted)CommitText(pasted);return true;
                case Key.Z: if(key.ShiftPressed)Redo();else Undo();return true;
                case Key.Y: Redo();return true;
                case Key.Home: SetCaret(0,key.ShiftPressed);return true;
                case Key.End: SetCaret(_text.Length,key.ShiftPressed);return true;
                default:return false;
            }
        }
        if(key.Keycode is Key.Backspace or Key.Delete)
        {
            if(Editable)
            {
                if(HasSelection())ReplaceSelection("");
                else if(key.Keycode==Key.Backspace)Replace(Previous(_caret),_caret,"");
                else Replace(_caret,Next(_caret,_text.Length),"");
            }
            return true;
        }
        if(key.Keycode is Key.Enter or Key.KpEnter or Key.Tab)
        {
            if(!Editable||key.Keycode==Key.Tab&&key.ShiftPressed)return false;
            ReplaceSelection(key.Keycode==Key.Tab?"\t":"\n");return true;
        }
        if(key.Keycode is Key.Left or Key.Right)
        {
            bool left=key.Keycode==Key.Left;
            int next=!key.ShiftPressed&&HasSelection()?(left?Math.Min(_caret,_anchor):Math.Max(_caret,_anchor)):
                left?Previous(_caret):Next(_caret,_text.Length);
            SetCaret(next,key.ShiftPressed);return true;
        }
        if(key.Keycode is Key.Up or Key.Down or Key.Home or Key.End or Key.Pageup or Key.Pagedown)
        {
            var font=FindThemeFont();var rows=Rows(font);int row=Locate(rows,_caret);
            if(key.Keycode is Key.Home or Key.End)
            {
                SetCaret(key.Keycode==Key.Home?rows[row].Start:rows[row].End,key.ShiftPressed);return true;
            }
            int delta=key.Keycode is Key.Pageup or Key.Pagedown?Math.Max(1,(int)(ContentHeight/RowHeight(font))):1;
            if(key.Keycode is Key.Up or Key.Pageup)delta=-delta;
            if(float.IsNaN(_goalX))_goalX=Width(font,rows[row].Start,_caret);
            SetCaret(OffsetAt(font,rows[Math.Clamp(row+delta,0,rows.Count-1)],_goalX),key.ShiftPressed,keepGoal:true);
            return true;
        }
        return Editable&&key.Unicode>=32;
    }

    internal override Vector2 Intrinsic=>ContentStyle?.GetMinimumSize()??new Vector2(8,8);
    internal override void DrawBuiltIn()
    {
        var area=new Rect2(Vector2.Zero,Size);
        if(ContentStyle is {} panel)DrawStyleBox(panel,area);
        else DrawRect(area,new Color(.14f,.14f,.17f));
        if(HasFocus()&&FindStyleBox("focus") is {} focus)DrawStyleBox(focus,area);
        var background=FindThemeColor("background_color")??Colors.Transparent;
        if(background.A>.01f)DrawRect(area,background);
        if(FindThemeFont() is not {} font)return;
        int point=FontSize;float h=RowHeight(font);
        var content=ContentBox();
        float left=content.Position.X,top=content.Position.Y,limit=content.End.X;
        var rows=Rows(font);int caretRow=Locate(rows,_caret);
        int first=Math.Clamp(_top,0,rows.Count-1);
        int count=Math.Min(rows.Count-first,Math.Max(1,(int)MathF.Ceiling(content.Size.Y/h)+1));
        int selectStart=Math.Min(_caret,_anchor),selectEnd=Math.Max(_caret,_anchor);
        var outline=TextOutline.Resolve(this);
        var selectedPaint=FindThemeColor("font_selected_color")??Colors.Transparent;
        var paint=GetThemeColor(Editable?"font_color":"font_readonly_color");
        for(int i=0;i<count;i++)
        {
            int n=first+i;var row=rows[n];float y=top+i*h;
            int start=_horizontal>0?OffsetAt(font,row,_horizontal):row.Start;
            if(start>row.Start&&Width(font,row.Start,start)>_horizontal)start=Previous(start);
            float x=left+Width(font,row.Start,start)-_horizontal;
            int end=OffsetAt(font,new Span(start,row.End),content.Size.X+Math.Max(0,left-x));
            if(end<row.End)end=Next(end,row.End);
            end=Math.Min(end,start+768);if(end<row.End&&char.IsLowSurrogate(_text[end]))end--;
            if(HasFocus()&&Editable&&HasPreedit&&n==Locate(rows,selectStart)&&selectStart>=start&&selectStart<=end)
            {
                float before=x+Width(font,start,selectStart);
                if(start<selectStart)outline.Draw(this,font,new(x,y+font.GetAscent(point)),_text[start..selectStart].Replace("\t","    "),point,paint);
                _preedit.Paint(this,font,point,new(before,y),h,limit-before,CaretWidth,outline);
                int suffix=Math.Clamp(selectEnd,selectStart,end);
                float after=before+font.GetStringSize(_preedit.Value,fontSize:point).X;
                if(after<limit&&suffix<end)outline.Draw(this,font,new(after,y+font.GetAscent(point)),_text[suffix..end].Replace("\t","    "),point,paint,limit-after);
                continue;
            }
            Rect2 selection=default;
            if(HasFocus()&&selectEnd>selectStart&&(selectEnd>start&&selectStart<=end))
            {
                float a=x+Width(font,start,Math.Clamp(selectStart,start,end)),b=x+Width(font,start,Math.Clamp(selectEnd,start,end));
                if(selectEnd>row.End&&end==row.End)b+=point/2f;
                selection=new(a,y,b-a,h);
                if(selection.HasArea())DrawRect(selection,FindThemeColor("selection_color")??new Color(.24f,.38f,.55f));
            }
            if(start<end)
                TextElements.DrawSelectedLine(this,font,new(x,y+font.GetAscent(point)),_text[start..end].Replace("\t","    "),
                    -1,point,paint,selectedPaint,
                    new(content.Position.X,y,content.Size.X,h),selection,outline);
            if(HasFocus()&&Editable&&!HasPreedit&&n==caretRow&&_caret>=start&&_caret<=end)
                DrawRect(new(x+Width(font,start,_caret),y,CaretWidth,h),GetThemeColor("caret_color"));
        }
        if(!HasPreedit&&_text.Length==0&&_placeholder.Length>0)
            outline.Draw(this,font,new(left,top+font.GetAscent(point)),_placeholder.Split('\n')[0],point,
                FindThemeColor("font_placeholder_color")??new Color(.6f,.6f,.6f),ContentWidth);
    }
}
