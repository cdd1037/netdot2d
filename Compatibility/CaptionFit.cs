using System.Globalization;
namespace Godot;

/// <summary>Fit single-line captions at grapheme boundaries.</summary>
public static class CaptionFit
{
    public static string Trim(Font font,string text,int size,float width,TextServer.OverrunBehavior mode)
    {
        if(mode==TextServer.OverrunBehavior.NoTrimming||font.GetStringSize(text,fontSize:size).X<=width)return text;
        int[] starts=StringInfo.ParseCombiningCharacters(text);
        int Fit(string suffix)
        {
            int low=0,high=starts.Length;
            while(low<high)
            {
                int mid=(low+high+1)/2;
                int end=mid==starts.Length?text.Length:starts[mid];
                if(font.GetStringSize(text[..end]+suffix,fontSize:size).X<=width)low=mid;
                else high=mid-1;
            }
            return low;
        }
        string suffix=mode>=TextServer.OverrunBehavior.TrimEllipsis&&font.GetStringSize("…",fontSize:size).X<=width?"…":"";
        int count=Fit(suffix);
        if(count<6&&suffix.Length>0&&mode<TextServer.OverrunBehavior.TrimEllipsisForce){suffix="";count=Fit(suffix);}
        string head=text[..(count==starts.Length?text.Length:starts[count])];
        if(count<starts.Length&&mode is TextServer.OverrunBehavior.TrimWord or TextServer.OverrunBehavior.TrimWordEllipsis or TextServer.OverrunBehavior.TrimWordEllipsisForce)
        {
            int boundary=head.LastIndexOf(' ');
            if(boundary>0)head=head[..boundary];
        }
        return head+suffix;
    }
}
