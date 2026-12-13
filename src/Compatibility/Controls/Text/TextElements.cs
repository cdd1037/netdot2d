using System.Globalization;
using System.Text;

namespace Godot;

/// <summary>Conversions between public Unicode scalar columns, string offsets and grapheme boundaries.</summary>
internal static class TextElements
{
    internal static int CountScalars(ReadOnlySpan<char> text)
    {
        int count=0;
        foreach(var rune in text.EnumerateRunes())count++;
        return count;
    }

    internal static int ScalarOffset(ReadOnlySpan<char> text,int column)
    {
        int offset=0;
        foreach(var rune in text.EnumerateRunes())
        {
            if(column--<=0)break;
            offset+=rune.Utf16SequenceLength;
        }
        return offset;
    }

    internal static int NextGrapheme(ReadOnlySpan<char> text,int start,int end)=>
        start<end?start+StringInfo.GetNextTextElementLength(text[start..end]):end;

    // An arbitrary offset may be inside a cluster. Moving either way takes it
    // to the same boundary as stepping through the whole supplied span.
    internal static int GraphemeBoundary(ReadOnlySpan<char> text,int offset,bool forward)
    {
        int previous=0;
        for(int start=0;start<text.Length;start=NextGrapheme(text,start,text.Length))
        {
            if(forward?start>offset:start>=offset)return forward?start:previous;
            previous=start;
        }
        return forward?text.Length:previous;
    }

    internal static void DrawSelectedLine(Control edit,Font font,Vector2 baseline,string text,
        float width,int point,Color ink,Color selectedInk,Rect2 line,Rect2 selection,TextOutline outline=default)
    {
        if(text.Length==0||width==0)return;
        outline.DrawOutline(edit,font,baseline,text,point,width);
        float selectedLeft=Math.Max(line.Position.X,selection.Position.X);
        float selectedRight=Math.Min(line.End.X,selection.End.X);
        if(selectedInk.A<=0||selectedInk==ink||selection.Size.Y<=0||selectedRight<=selectedLeft)
        {
            edit.DrawString(font,baseline,text,width:width,fontSize:point,modulate:ink);
            return;
        }
        // Keep one shaped run. Recolor it through disjoint clips rather than
        // splitting ligatures or changing kerning at selection boundaries.
        Paint(line.Position.X,selectedLeft,ink);
        Paint(selectedLeft,selectedRight,selectedInk);
        Paint(selectedRight,line.End.X,ink);

        void Paint(float from,float through,Color tint)
        {
            if(through<=from)return;
            int first=edit.DrawCommandCount;
            edit.DrawString(font,baseline,text,width:width,fontSize:point,modulate:tint);
            edit.ClipDrawCommandsFrom(first,new(from,line.Position.Y,through-from,line.Size.Y));
        }
    }

    internal static string SingleLine(string? text)=>(text??"").Replace("\r","").Replace("\n","").Replace("\t","");
}
