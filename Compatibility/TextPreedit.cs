namespace Godot;

/// <summary>Transient IME text; never part of the editor's value, signals, or undo stack.</summary>
internal readonly record struct TextPreedit(string Value,int Cursor,int SelectionEnd)
{
    public bool Active=>!string.IsNullOrEmpty(Value);
    public static TextPreedit Create(string value,int start,int length)
    {
        value=value.Replace("\r","").Replace("\n","").Replace("\t","").Replace("\0","");
        int count=0;
        foreach(var rune in value.EnumerateRunes())count++;
        int cursor=start<0?count:Math.Min(start,count);
        return new(value,Offset(value,cursor),Offset(value,cursor+Math.Clamp(length,0,count-cursor)));
    }
    private static int Offset(string value,int count)
    {
        int at=0;
        foreach(var rune in value.EnumerateRunes())
        {
            if(count--==0)break;
            at+=rune.Utf16SequenceLength;
        }
        return at;
    }
    public float CursorWidth(Font font,int size)=>font.GetStringSize(Value[..Cursor],fontSize:size).X;
    public void Paint(Control control,Font font,int size,Vector2 position,float height,float maxWidth,float caretWidth=1)
    {
        if(maxWidth<=0)return;
        float Width(string value)=>font.GetStringSize(value,fontSize:size).X;
        float width=Math.Min(maxWidth,Width(Value)),cursor=Math.Min(width,CursorWidth(font,size));
        float end=Math.Min(width,Width(Value[..SelectionEnd]));
        if(end>cursor)
            control.DrawRect(new(position.X+cursor,position.Y,end-cursor,height),
                control.FindThemeColor("selection_color")??new Color(.24f,.38f,.55f));
        var color=control.GetThemeColor("font_color");
        control.DrawString(font,position+new Vector2(0,font.GetAscent(size)),Value,width:maxWidth,fontSize:size,modulate:color);
        control.DrawRect(new(position.X,position.Y+height-1,width,1),color);
        control.DrawRect(new(position.X+cursor,position.Y,caretWidth,height),control.GetThemeColor("caret_color"));
    }
}
