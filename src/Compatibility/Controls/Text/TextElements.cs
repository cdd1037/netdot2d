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

    internal static string SingleLine(string? text)=>(text??"").Replace("\r","").Replace("\n","").Replace("\t","");
}
