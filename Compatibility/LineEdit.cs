using System.Globalization;
using System.Text;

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
        if(FindThemeFont() is not {} font)return new(6,0,1,Math.Max(1,Size.Y));
        var view=DisplayLine(font);
        var at=HasPreedit?Math.Min(_caret,_anchor):_caret;
        float x=view.X+Width(font,_text[Offset(_text,view.Start)..Offset(_text,Math.Clamp(at,view.Start,view.End))]);
        if(HasPreedit)x+=_preedit.CursorWidth(font,FontSize);
        float height=font.GetHeight(FontSize);
        return new(Math.Clamp(x,0,Size.X),Math.Max(0,(Size.Y-height)/2),1,height);
    }
    private int FontSize=>GetThemeFontSize("font_size");
    private bool _queued,_preserveFocusSelection,_editable=true,_clearButton;
    public LineEdit()
    {
        FocusMode=FocusModeEnum.All;
        FocusEntered+=()=>{_preserveFocusSelection=SelectAllOnFocus;if(SelectAllOnFocus)SelectAll();QueueRedraw();};
        FocusExited+=()=>{_preserveFocusSelection=false;_preedit=default;Deselect();QueueRedraw();};
    }
    public string Text {get=>_text;set{_preedit=default;_text=Limit(SingleLine(value),MaxLength);_caret=_anchor=_scroll=0;QueueRedraw();}}
    public void Clear()=>Text="";
    public string PlaceholderText {get=>_placeholder;set{_placeholder=SingleLine(value);QueueRedraw();}}
    public bool Editable {get=>_editable;set{_editable=value;QueueRedraw();}}
    public bool KeepEditingOnTextSubmit {get;set;}=true;
    public bool SelectAllOnFocus {get;set;}
    public int MaxLength {get;set;}
    public bool ContextMenuEnabled {get;set;}=true;
    public bool ClearButtonEnabled {get=>_clearButton;set{_clearButton=value;QueueRedraw();}}
    private HorizontalAlignment _alignment;
    public HorizontalAlignment Alignment {get=>_alignment;set{_alignment=value;QueueRedraw();}}
    public int CaretColumn {get=>_caret;set{bool selected=HasSelection();_caret=Math.Clamp(value,0,Length(_text));if(!selected)_anchor=_caret;QueueRedraw();}}
    public event Action<string>? TextChanged,TextSubmitted;
    public bool HasSelection()=>_anchor!=_caret;
    public int GetSelectionFromColumn()=>HasSelection()?Math.Min(_anchor,_caret):-1;
    public int GetSelectionToColumn()=>HasSelection()?Math.Max(_anchor,_caret):-1;
    public string GetSelectedText()=>HasSelection()?
        _text[Offset(_text,GetSelectionFromColumn())..Offset(_text,GetSelectionToColumn())]:"";
    public void SelectAll(){_anchor=0;_caret=Length(_text);QueueRedraw();}
    public void Deselect(){_anchor=_caret;QueueRedraw();}
    public void Select(int from=0,int to=-1)
    {
        int n=Length(_text);_anchor=Math.Clamp(from,0,n);_caret=to<0?n:Math.Clamp(to,0,n);QueueRedraw();
    }
    public void InsertTextAtCaret(string value)
    {
        string line=SingleLine(value);
        if(MaxLength>0)line=Limit(line,Math.Max(0,MaxLength-Length(_text)),true);
        _text=_text.Insert(Offset(_text,_caret),line);_caret+=Length(line);_anchor=_caret;QueueRedraw();
    }
    public void DeleteText(int fromColumn,int toColumn)
    {
        if(fromColumn<0||toColumn<fromColumn||toColumn>Length(_text))throw new ArgumentOutOfRangeException(nameof(fromColumn));
        if(fromColumn==toColumn)return;
        int from=Offset(_text,fromColumn),to=Offset(_text,toColumn);
        _text=_text.Remove(from,to-from);
        _caret-=Math.Clamp(_caret-fromColumn,0,toColumn-fromColumn);_anchor=_caret;QueueRedraw();
        if(_queued)return;
        if(!IsInsideTree())return;
        _queued=true;Callable.From(()=>{if(!_queued)return;_queued=false;if(!IsFreed)TextChanged?.Invoke(_text);}).CallDeferred();
    }
    public int GetPreviousCompositeCharacterColumn(int column)=>Composite(column,false);
    public int GetNextCompositeCharacterColumn(int column)=>Composite(column,true);
    private int Composite(int column,bool forward)
    {
        int offset=Offset(_text,Math.Clamp(column,0,Length(_text))),previous=0;
        foreach(int start in StringInfo.ParseCombiningCharacters(_text))
        {
            if(forward&&start>offset)return Length(_text[..start]);
            if(!forward&&start>=offset)return Length(_text[..previous]);
            previous=start;
        }
        return Length(forward?_text:_text[..previous]);
    }
    public void CommitText(string value)
    {
        if(!Editable)return;
        if(HasPreedit){_preedit=default;QueueRedraw();}
        string line=SingleLine(value);
        if(line.Length==0)return;
        string prev=_text;
        int from=Math.Min(_anchor,_caret),to=Math.Max(_anchor,_caret);
        if(MaxLength>0)line=Limit(line,Math.Max(0,MaxLength-(Length(prev)-(to-from))),true);
        int start=Offset(prev,from),end=Offset(prev,to);
        _text=prev[..start]+line+prev[end..];
        _anchor=_caret=from+Length(line);
        QueueRedraw();
        EmitTextChange(prev);
    }
    private void EmitTextChange(string prev)
    {if(_text!=prev){_queued=false;TextChanged?.Invoke(_text);}}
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
                        string previous=_text;
                        DeleteText(GetSelectionFromColumn(),GetSelectionToColumn());
                        EmitTextChange(previous);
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
                Key.Home=>0,Key.End=>Length(_text),
                _ when !key.ShiftPressed&&HasSelection()=>left?GetSelectionFromColumn():GetSelectionToColumn(),
                _=>Composite(_caret,!left)
            };
            _caret=next;if(!key.ShiftPressed)_anchor=next;QueueRedraw();return true;
        }
        if(key.Keycode is Key.Backspace or Key.Delete)
        {
            string prev=_text;
            if(Editable)
            {
                int from=HasSelection()?GetSelectionFromColumn():key.Keycode==Key.Backspace?Composite(_caret,false):_caret;
                int to=HasSelection()?GetSelectionToColumn():key.Keycode==Key.Delete?Composite(_caret,true):_caret;
                DeleteText(from,to);EmitTextChange(prev);
            }
            return true;
        }
        return Editable&&key.Unicode>=32;
    }
    internal override bool BuiltInEditKey(InputEventKey key)=>EditKey(key);
    internal override bool BuiltInPointerDown(Vector2 at)=>PointerDown(CanvasToLocal(at).X);
    public bool PointerDown(float x)
    {
        if(ClearButtonEnabled&&Editable&&_text.Length>0&&x>=Size.X-20)
        {string prev=_text;Text="";EmitTextChange(prev);return true;}
        if(_preserveFocusSelection){_preserveFocusSelection=false;if(HasSelection())return true;}
        var font=FindThemeFont();
        if(font is null){_caret=_anchor=Length(_text);QueueRedraw();return true;}
        var view=DisplayLine(font);
        float best=float.MaxValue;
        for(int at=view.Start;at<=view.End;at++)
        {
            float d=MathF.Abs(x-(view.X+Width(font,_text[Offset(_text,view.Start)..Offset(_text,at)])));
            if(d<best){best=d;_caret=_anchor=at;}
        }
        QueueRedraw();return true;
    }
    private float Width(Font font,string value)=>font.GetStringSize(value,fontSize:FontSize).X;
    private (int Start,int End,float X) DisplayLine(Font font)
    {
        int count=Length(_text);
        float span=MathF.Max(0,Size.X-12-(ClearButtonEnabled&&count>0?16:0));
        float all=Width(font,_text);
        if(all<=span)
        {
            _scroll=0;return (0,count,6+(_alignment==HorizontalAlignment.Center?(span-all)/2:
                _alignment==HorizontalAlignment.Right?span-all:0));
        }
        _scroll=Math.Min(_scroll,_caret);
        while(_scroll<_caret&&Width(font,_text[Offset(_text,_scroll)..Offset(_text,_caret)])>span)
            _scroll=Composite(_scroll,true);
        int end=_scroll;
        while(end<count)
        {
            int next=Composite(end,true);
            if(Width(font,_text[Offset(_text,_scroll)..Offset(_text,next)])>span)break;
            end=next;
        }
        return (_scroll,end,6);
    }
    internal override Vector2 Intrinsic=>new(32,FontSize+12);
    public override void _Draw()
    {
        var box=new Rect2(Vector2.Zero,Size);
        string state=Editable?"normal":"read_only";
        if(FindStyleBox(state) is {} panel)DrawStyleBox(panel,box);
        else DrawRect(box,new Color(.14f,.14f,.14f));
        if(HasFocus()&&FindStyleBox("focus") is {} focus)DrawStyleBox(focus,box);
        if(FindThemeFont() is not {} font)return;
        var view=DisplayLine(font);
        int start=Offset(_text,view.Start);
        float X(int column)=>view.X+Width(font,_text[start..Offset(_text,Math.Clamp(column,view.Start,view.End))]);
        float ascent=font.GetAscent(FontSize),height=ascent+font.GetDescent(FontSize),top=Math.Max(0,(Size.Y-height)/2);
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
            float x=X(from),limit=Size.X-6-(ClearButtonEnabled&&_text.Length>0?16:0);
            if(from>view.Start)DrawString(font,new(view.X,top+ascent),_text[start..Offset(_text,from)],fontSize:FontSize,modulate:paint);
            _preedit.Paint(this,font,FontSize,new(x,top),height,limit-x);
            float end=x+Width(font,_preedit.Value);
            if(end<limit&&through<view.End)DrawString(font,new(end,top+ascent),_text[Offset(_text,through)..Offset(_text,view.End)],
                width:limit-end,fontSize:FontSize,modulate:paint);
        }
        else
        {
            string show=_text.Length==0?_placeholder:_text[start..Offset(_text,view.End)];
            if(show.Length>0)DrawString(font,new(view.X,top+ascent),show,width:Math.Max(1,Size.X-view.X-6),
                fontSize:FontSize,modulate:_text.Length==0?new Color(.6f,.6f,.6f):paint);
            if(HasFocus()&&Editable)DrawRect(new(X(_caret),top,1,height),GetThemeColor("caret_color"));
        }
        if(ClearButtonEnabled&&Editable&&_text.Length>0)
            DrawString(font,new(Math.Max(0,Size.X-17),top+ascent),"×",fontSize:FontSize);
    }
    private static string SingleLine(string? text)=>(text??"").Replace("\r","").Replace("\n","").Replace("\t","");
    private static int Length(string text){int len=0;foreach(var rune in text.EnumerateRunes())len++;return len;}
    private static int Offset(string text,int scalar)
    {
        int offset=0;foreach(var rune in text.EnumerateRunes()){if(scalar--<=0)break;offset+=rune.Utf16SequenceLength;}
        return offset;
    }
    private static string Limit(string text,int count,bool bounded=false)=>count>0||bounded?text[..Offset(text,count)]:text;
}
