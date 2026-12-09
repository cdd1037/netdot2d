using static Godot.TextElements;

namespace Godot;

public class LineEdit:Control,ITextInputControl
{
    private string _text="",_placeholder="";
    private int _caret,_anchor,_scroll;
    private TextPreedit _preedit;
    public bool HasPreedit=>_preedit.Active;
    public void SetPreedit(string text,int start,int length)
    {
        var next=TextPreedit.Create(text,start,length);
        if(next!=_preedit){_preedit=next;QueueRedraw();}
    }
    public Rect2 PreeditCaret()
    {
        var box=TextBox();
        if(FindThemeFont() is not {} font)return new(box.Left,box.Top,CaretWidth,Math.Max(1,box.Height));
        var view=DisplayLine(font,box);
        var at=HasPreedit?Math.Min(_caret,_anchor):_caret;
        float x=CaretX(font,box,view,at);
        if(HasPreedit)x+=_preedit.CursorWidth(font,FontSize);
        float height=font.GetHeight(FontSize);
        return new(Math.Clamp(x,box.Left,box.Right),TextTop(box,height),CaretWidth,height);
    }
    private int FontSize=>GetThemeFontSize("font_size");
    private int CaretWidth=>Math.Max(1,FindThemeConstant("caret_width")??1);
    private bool _caretForce;
    public bool CaretForceDisplayed
    {get=>_caretForce;set{if(_caretForce!=value){_caretForce=value;QueueRedraw();}}}
    private StyleBox? TextStyle=>FindStyleBox(Editable?"normal":"read_only");
    private Vector2 ClearIconSize=>FindThemeIcon("clear")?.GetSize()??new Vector2(12,12);
    private bool HasClear=>ClearButtonEnabled&&Editable&&_text.Length>0;
    private readonly record struct EditBox(float Left,float Right,float Top,float Height,bool Themed)
    {
        public float Width=>Right-Left;
    }
    private EditBox TextBox()
    {
        var style=TextStyle;
        float left=style?.GetMargin(Side.Left)??4,top=style?.GetMargin(Side.Top)??4;
        float right=Size.X-(style?.GetMargin(Side.Right)??4)-(HasClear?ClearIconSize.X:0);
        return new(left,MathF.Max(left,right),top,Size.Y-top-(style?.GetMargin(Side.Bottom)??4),style is not null);
    }
    private static float TextTop(EditBox box,float height)=>box.Themed?
        (int)(box.Top+(box.Height-height)/2):MathF.Max(0,(box.Height-height)/2);
    private bool _deleteSignalPending,_preserveFocusSelection,_editable=true,_clearButton;
    private long _deleteSignalVersion;
    public LineEdit()
    {
        FocusMode=FocusModeEnum.All;
        FocusEntered+=()=>{_preserveFocusSelection=SelectAllOnFocus;if(SelectAllOnFocus)SelectAll();QueueRedraw();};
        FocusExited+=()=>{_preserveFocusSelection=false;_preedit=default;Deselect();QueueRedraw();};
    }
    public string Text {get=>_text;set{_preedit=default;_text=ClampLength(SingleLine(value));_caret=_anchor=_scroll=0;QueueRedraw();}}
    public void Clear()=>Text="";
    public string PlaceholderText {get=>_placeholder;set{_placeholder=SingleLine(value);QueueRedraw();}}
    public bool Editable {get=>_editable;set{if(_editable!=value){_editable=value;InvalidateLayout();QueueRedraw();}}}
    public bool KeepEditingOnTextSubmit {get;set;}=true;
    public bool SelectAllOnFocus {get;set;}
    public int MaxLength {get;set;}
    public bool ContextMenuEnabled {get;set;}=true;
    public bool ClearButtonEnabled {get=>_clearButton;set{if(_clearButton!=value){_clearButton=value;InvalidateLayout();QueueRedraw();}}}
    private HorizontalAlignment _alignment;
    public HorizontalAlignment Alignment {get=>_alignment;set{_alignment=value;QueueRedraw();}}
    public int CaretColumn {get=>_caret;set{bool selected=HasSelection();_caret=Math.Clamp(value,0,CountScalars(_text));if(!selected)_anchor=_caret;QueueRedraw();}}
    public event Action<string>? TextChanged,TextSubmitted;
    public bool HasSelection()=>_anchor!=_caret;
    public int GetSelectionFromColumn()=>HasSelection()?Math.Min(_anchor,_caret):-1;
    public int GetSelectionToColumn()=>HasSelection()?Math.Max(_anchor,_caret):-1;
    public string GetSelectedText()=>HasSelection()?
        _text[ScalarOffset(_text,GetSelectionFromColumn())..ScalarOffset(_text,GetSelectionToColumn())]:"";
    public void SelectAll(){_anchor=0;_caret=CountScalars(_text);QueueRedraw();}
    public void Deselect(){_anchor=_caret;QueueRedraw();}
    public void Select(int from=0,int to=-1)
    {
        int n=CountScalars(_text);_anchor=Math.Clamp(from,0,n);_caret=to<0?n:Math.Clamp(to,0,n);QueueRedraw();
    }
    public void InsertTextAtCaret(string value)
    {
        string line=SingleLine(value);
        if(MaxLength>0)line=Prefix(line,Math.Max(0,MaxLength-CountScalars(_text)));
        _text=_text.Insert(ScalarOffset(_text,_caret),line);_caret+=CountScalars(line);_anchor=_caret;QueueRedraw();
    }
    public void DeleteText(int fromColumn,int toColumn)
    {
        if(!RemoveColumns(fromColumn,toColumn)||_deleteSignalPending||GetTree() is not {} tree)return;
        _deleteSignalPending=true;
        long version=++_deleteSignalVersion;
        tree.Defer(()=>
        {
            if(!_deleteSignalPending||version!=_deleteSignalVersion)return;
            _deleteSignalPending=false;
            if(!IsFreed)TextChanged?.Invoke(_text);
        });
    }

    private bool RemoveColumns(int fromColumn,int toColumn)
    {
        if(fromColumn<0||toColumn<fromColumn||toColumn>CountScalars(_text))
            throw new ArgumentOutOfRangeException(nameof(fromColumn));
        if(fromColumn==toColumn)return false;
        int from=ScalarOffset(_text,fromColumn),to=ScalarOffset(_text,toColumn);
        _text=_text.Remove(from,to-from);
        _caret-=Math.Clamp(_caret-fromColumn,0,toColumn-fromColumn);
        _anchor=_caret;QueueRedraw();
        return true;
    }

    private void DeleteFromKeyboard(int fromColumn,int toColumn)
    {
        if(RemoveColumns(fromColumn,toColumn))NotifyTextChanged();
    }

    public int GetPreviousCompositeCharacterColumn(int column)=>Composite(column,false);
    public int GetNextCompositeCharacterColumn(int column)=>Composite(column,true);
    private int Composite(int column,bool forward)
    {
        int offset=ScalarOffset(_text,column);
        int boundary=GraphemeBoundary(_text,offset,forward);
        return CountScalars(_text.AsSpan(0,boundary));
    }

    public void CommitText(string value)
    {
        if(!Editable)return;
        if(HasPreedit){_preedit=default;QueueRedraw();}
        string line=SingleLine(value);
        if(line.Length==0)return;
        string prev=_text;
        int from=Math.Min(_anchor,_caret),to=Math.Max(_anchor,_caret);
        if(MaxLength>0)line=Prefix(line,Math.Max(0,MaxLength-(CountScalars(prev)-(to-from))));
        int start=ScalarOffset(prev,from),end=ScalarOffset(prev,to);
        _text=prev[..start]+line+prev[end..];
        _anchor=_caret=from+CountScalars(line);
        QueueRedraw();
        if(_text!=prev)NotifyTextChanged();
    }
    private void NotifyTextChanged()
    {
        _deleteSignalPending=false;
        TextChanged?.Invoke(_text);
    }

    private string ClampLength(string text)=>MaxLength>0?Prefix(text,MaxLength):text;
    private static string Prefix(string text,int scalarCount)=>text[..ScalarOffset(text,scalarCount)];
    public bool EditKey(InputEventKey key)
    {
        if(!key.Pressed)return false;
        bool command=key.CtrlPressed||key.MetaPressed;
        if(key.AltPressed)return false;
        if(command)
        {
            switch(key.Keycode)
            {
                case Key.A: SelectAll();return true;
                case Key.C:
                    if(HasSelection())DisplayServer.ClipboardSet(GetSelectedText());
                    return true;
                case Key.X:
                    if(Editable&&HasSelection())
                    {
                        DisplayServer.ClipboardSet(GetSelectedText());
                        DeleteFromKeyboard(GetSelectionFromColumn(),GetSelectionToColumn());
                    }
                    return true;
                case Key.V:
                    if(Editable)CommitText(DisplayServer.ClipboardGet());
                    return true;
                default:return false;
            }
        }
        if(key.Keycode is Key.Enter or Key.KpEnter)
        {TextSubmitted?.Invoke(_text);if(!KeepEditingOnTextSubmit)ReleaseFocus();return true;}
        if(key.Keycode is Key.Left or Key.Right or Key.Home or Key.End)
        {
            bool left=key.Keycode==Key.Left;
            int next=key.Keycode switch
            {
                Key.Home=>0,Key.End=>CountScalars(_text),
                _ when !key.ShiftPressed&&HasSelection()=>left?GetSelectionFromColumn():GetSelectionToColumn(),
                _=>Composite(_caret,!left)
            };
            _caret=next;if(!key.ShiftPressed)_anchor=next;QueueRedraw();return true;
        }
        if(key.Keycode is Key.Backspace or Key.Delete)
        {
            if(Editable)
            {
                int from=HasSelection()?GetSelectionFromColumn():key.Keycode==Key.Backspace?Composite(_caret,false):_caret;
                int to=HasSelection()?GetSelectionToColumn():key.Keycode==Key.Delete?Composite(_caret,true):_caret;
                DeleteFromKeyboard(from,to);
            }
            return true;
        }
        return Editable&&key.Unicode>=32;
    }
    internal override bool BuiltInEditKey(InputEventKey key)=>EditKey(key);
    internal override bool BuiltInPointerDown(Vector2 at)=>PointerDown(CanvasToLocal(at).X);
    public bool PointerDown(float x)
    {
        var box=TextBox();
        if(HasClear&&x>=box.Right&&x<box.Right+ClearIconSize.X)
        {string prev=_text;Text="";if(_text!=prev)NotifyTextChanged();return true;}
        if(_preserveFocusSelection){_preserveFocusSelection=false;if(HasSelection())return true;}
        var font=FindThemeFont();
        if(font is null){_caret=_anchor=CountScalars(_text);QueueRedraw();return true;}
        var view=DisplayLine(font,box);
        float best=float.MaxValue;
        for(int at=view.Start;at<=view.End;at++)
        {
            float d=MathF.Abs(x-(view.X+Width(font,_text[ScalarOffset(_text,view.Start)..ScalarOffset(_text,at)])));
            if(d<best){best=d;_caret=_anchor=at;}
        }
        QueueRedraw();return true;
    }
    private float Width(Font font,string value)=>font.GetStringSize(value,fontSize:FontSize).X;
    private float AlignedX(EditBox box,float width)
    {
        float extra=MathF.Max(0,box.Width-width);
        return box.Left+(_alignment==HorizontalAlignment.Center?(box.Themed?(int)(extra/2):extra/2):
            _alignment==HorizontalAlignment.Right?extra:0);
    }
    private float CaretX(Font font,EditBox box,(int Start,int End,float X) view,int column)=>
        _text.Length==0?AlignedX(box,0):view.X+Width(font,_text[ScalarOffset(_text,view.Start)..ScalarOffset(_text,Math.Clamp(column,view.Start,view.End))]);
    private (int Start,int End,float X) DisplayLine(Font font,EditBox box)
    {
        int count=CountScalars(_text);
        float span=box.Width;
        float all=Width(font,count==0&&!HasPreedit?_placeholder:_text);
        if(count==0||all<=span)
        {
            _scroll=0;return (0,count,AlignedX(box,all));
        }
        _scroll=Math.Min(_scroll,_caret);
        while(_scroll<_caret&&Width(font,_text[ScalarOffset(_text,_scroll)..ScalarOffset(_text,_caret)])>span)
            _scroll=Composite(_scroll,true);
        int end=_scroll;
        while(end<count)
        {
            int next=Composite(end,true);
            if(Width(font,_text[ScalarOffset(_text,_scroll)..ScalarOffset(_text,next)])>span)break;
            end=next;
        }
        return (_scroll,end,box.Left);
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            var font=FindThemeFont();int px=FontSize;
            float width=(font?.GetStringSize("W",fontSize:px).X??px*.75f)*Math.Max(0,FindThemeConstant("minimum_character_width")??4);
            float height=font?.GetHeight(px)??px;
            if(ClearButtonEnabled){var icon=ClearIconSize;width+=icon.X;height=MathF.Max(height,icon.Y);}
            var normal=FindStyleBox("normal")?.GetMinimumSize()??new Vector2(8,8);
            var readOnly=FindStyleBox("read_only")?.GetMinimumSize()??new Vector2(8,8);
            return new(width+MathF.Max(normal.X,readOnly.X),height+MathF.Max(normal.Y,readOnly.Y));
        }
    }
    public override void _Draw()
    {
        var box=new Rect2(Vector2.Zero,Size);
        if(TextStyle is {} panel)DrawStyleBox(panel,box);
        else DrawRect(box,new Color(.14f,.14f,.14f));
        if(HasFocus()&&FindStyleBox("focus") is {} focus)DrawStyleBox(focus,box);
        if(FindThemeFont() is not {} font)return;
        var textBox=TextBox();
        var view=DisplayLine(font,textBox);
        int start=ScalarOffset(_text,view.Start);
        float X(int column)=>CaretX(font,textBox,view,column);
        float ascent=font.GetAscent(FontSize),height=ascent+font.GetDescent(FontSize),top=TextTop(textBox,height);
        bool composing=HasFocus()&&Editable&&HasPreedit;
        if(HasFocus()&&HasSelection()&&!composing)
        {
            float left=X(GetSelectionFromColumn()),right=X(GetSelectionToColumn());
            DrawRect(new(left,top,right-left,height),FindThemeColor("selection_color")??new Color(.24f,.38f,.55f));
        }
        var paint=GetThemeColor(Editable?"font_color":"font_uneditable_color");
        if(composing)
        {
            int from=Math.Clamp(Math.Min(_anchor,_caret),view.Start,view.End);
            int through=Math.Clamp(Math.Max(_anchor,_caret),from,view.End);
            float x=X(from),limit=textBox.Right;
            if(from>view.Start)DrawString(font,new(view.X,top+ascent),_text[start..ScalarOffset(_text,from)],fontSize:FontSize,modulate:paint);
            _preedit.Paint(this,font,FontSize,new(x,top),height,limit-x,CaretWidth);
            float end=x+Width(font,_preedit.Value);
            if(end<limit&&through<view.End)DrawString(font,new(end,top+ascent),_text[ScalarOffset(_text,through)..ScalarOffset(_text,view.End)],
                width:limit-end,fontSize:FontSize,modulate:paint);
        }
        else
        {
            string show=_text.Length==0?_placeholder:_text[start..ScalarOffset(_text,view.End)];
            if(show.Length>0&&textBox.Right>view.X)DrawString(font,new(view.X,top+ascent),show,width:textBox.Right-view.X,
                fontSize:FontSize,modulate:_text.Length==0?FindThemeColor("font_placeholder_color")??new Color(.6f,.6f,.6f):paint);
            if(CaretForceDisplayed||HasFocus()&&Editable)DrawRect(new(X(_caret),top,CaretWidth,height),GetThemeColor("caret_color"));
        }
        if(HasClear)
        {
            var iconSize=ClearIconSize;
            if(FindThemeIcon("clear") is {} clear)
                DrawTexture(clear,new(textBox.Right,textBox.Top+(textBox.Height-iconSize.Y)/2));
            else DrawString(font,new(textBox.Right,top+ascent),"×",HorizontalAlignment.Center,iconSize.X,FontSize);
        }
    }
}
