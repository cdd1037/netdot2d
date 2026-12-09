using System.Globalization;
using System.Text;
using Godot;

internal static partial class UnitChecks
{
    private static void TextEditingBoundaries()
    {
        foreach(string text in new[]{"","A😊e\u0301中","👨‍👩‍👧‍👦a","🇨🇳🇯🇵x","👍🏽́\r\nZ","\ud800x\udc00"})
        {
            var reference=StringInfo.ParseCombiningCharacters(text);
            var offsets=new List<int>{0};
            foreach(var rune in text.EnumerateRunes())offsets.Add(offsets[^1]+rune.Utf16SequenceLength);
            Check(TextElements.CountScalars(text)==offsets.Count-1,"scalar count agrees with .NET");
            for(int i=-1;i<=offsets.Count;i++)
                Check(TextElements.ScalarOffset(text,i)==offsets[Math.Clamp(i,0,offsets.Count-1)],"clamped scalar offset");
            for(int i=0;i<=text.Length;i++)
            {
                int previous=reference.LastOrDefault(start=>start<i);
                int next=reference.Where(start=>start>i).DefaultIfEmpty(text.Length).First();
                Check(TextElements.GraphemeBoundary(text,i,false)==previous&&
                    TextElements.GraphemeBoundary(text,i,true)==next,"grapheme boundaries agree with .NET at every UTF-16 offset");
            }
            var line=new LineEdit{Text=text};
            string value=line.Text;
            var effective=StringInfo.ParseCombiningCharacters(value);
            if(effective.Length>0)
                Check(line.GetNextCompositeCharacterColumn(-100)==TextElements.CountScalars(
                    value.AsSpan(0,effective.Length==1?value.Length:effective[1])),
                    "public LineEdit movement retains scalar columns and lower clamping");
        }

        var ime=TextPreedit.Create("A😊e\u0301\r\n\0\t",1,2);
        Check(ime.Value=="A😊e\u0301"&&ime.Cursor==1&&ime.SelectionEnd==4,"IME keeps scalar selection and strips control delimiters");
        ime=TextPreedit.Create("中文🎮",-1,10);
        Check(ime.Cursor==4&&ime.SelectionEnd==4,"unspecified IME caret uses the end");

        var edit=new TextEdit{Text="A\r\n🇨🇳e\u0301\r\n😊"};
        edit.SetCaretLine(1);edit.SetCaretColumn(4);
        Check(edit.GetCaretLine()==1&&edit.GetCaretColumn()==4,"multi-line caret is line-relative in Unicode scalars");
        edit.EditKey(new InputEventKey {Keycode=Key.Backspace,Pressed=true});
        Check(edit.Text=="A\n🇨🇳\n😊"&&edit.GetCaretColumn()==2,"multi-line deletion preserves neighboring combined characters");
        Console.WriteLine("PASS shared Unicode boundary conversions and IME offsets");
    }

    private static void LineEditDeleteSignals()
    {
        using var owner=new SceneTree(_=>null);
        var line=new LineEdit{Text="ABCDEF"};
        owner.Start(line);
        using var other=new SceneTree(_=>null);
        List<string> trace=[];
        line.TextChanged+=text=>trace.Add(text);

        line.DeleteText(0,1);line.DeleteText(0,1);
        other.Flush();
        Check(trace.Count==0&&line.Text=="CDEF","public deletes wait for the owning tree, even when another tree is active");
        owner.Flush();
        Check(trace.SequenceEqual(new[]{"CDEF"}),"public deletes coalesce");

        line.DeleteText(0,1);
        line.CaretColumn=3;
        line.EditKey(new InputEventKey {Keycode=Key.Backspace,Pressed=true});
        Check(trace.SequenceEqual(new[]{"CDEF","DE"}),"keyboard deletion reports immediately and supersedes the pending value");
        owner.Defer(()=>trace.Add("between"));
        line.DeleteText(0,1);
        owner.Flush();
        Check(trace.SequenceEqual(new[]{"CDEF","DE","between","E"}),"cancelled notifications never steal a later deferred slot");

        line.Text="🍉X";
        line.Select(0,1);
        line.EditKey(new InputEventKey {Keycode=Key.X,CtrlPressed=true,Pressed=true});
        owner.Flush();
        Check(line.Text=="X"&&trace.Count==5&&trace[^1]=="X"&&DisplayServer.ClipboardGet()=="🍉",
            "cut uses one immediate signal and copies an intact scalar");
        var cut=new InputEventKey {Keycode=Key.X,CtrlPressed=true,Pressed=true};
        var paste=new InputEventKey {Keycode=Key.V,CtrlPressed=true,Pressed=true};
        line.Text="read-only";line.SelectAll();line.Editable=false;
        DisplayServer.ClipboardSet("marker");
        line.EditKey(cut);
        Check(line.Text=="read-only"&&DisplayServer.ClipboardGet()=="marker","read-only LineEdit consumes cut without copying");
        var multi=new TextEdit {Text="read-only",Editable=false};
        multi.SelectAll();multi.EditKey(cut);
        Check(multi.Text=="read-only"&&DisplayServer.ClipboardGet()=="read-only","read-only TextEdit retains its existing copy-on-cut policy");
        line.Editable=multi.Editable=true;
        line.SetPreedit("中",1,0);multi.SetPreedit("中",1,0);
        DisplayServer.ClipboardSet("");
        line.EditKey(paste);multi.EditKey(paste);
        Check(!line.HasPreedit&&multi.HasPreedit&&line.Text==multi.Text,
            "an empty paste leaves text untouched and preserves each control's IME behavior");
        Console.WriteLine("PASS LineEdit immediate and deferred deletion signals");
    }
}
