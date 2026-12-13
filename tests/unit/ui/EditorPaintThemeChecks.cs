using Godot;

internal static partial class UnitChecks
{
    private static void EditorAndSeparatorPaintTheme()
    {
        var theme=new Theme {DefaultFont=new FontFile("",_=>(10,4),(value,_,_)=>value.Length*8)};
        var root=new Control {Theme=theme};
        var line=new LineEdit {Size=new(200,32),PlaceholderText="placeholder"};
        var text=new TextEdit {Size=new(220,100),PlaceholderText="placeholder"};
        var separator=new HSeparator {Size=new(200,24)};
        root.AddChild(line);
        root.AddChild(text);
        root.AddChild(separator);
        using var scene=new SceneTree(_=>null){ViewportSize=new(300,250)};
        scene.Start(root);
        var focus=new UiFocus([line,text]);
        focus.Attach();scene.Root.FocusOwner=()=>focus.Focused;
        var outline=new Color(1,0,0);
        var overlay=new Color(.2f,.9f,.3f,.65f);
        theme.SetColor("background_color","TextEdit",overlay);
        theme.SetConstant("separation","Separator",18);
        theme.SetStylebox("separator","Separator",new StyleBoxFlat {BgColor=outline,ContentMarginTop=2,ContentMarginBottom=2});
        Check(separator.GetThemeConstant("separation")==18&&separator.Intrinsic.Y==18&&separator.DrawList().Any(c=>c.Color==outline),
            "horizontal separator uses inherited Separator style and sizing");
        separator.AddThemeConstantOverride("separation",0);
        Check(separator.Intrinsic.Y==0,"separator instance override can prescribe zero spacing");

        foreach(var (editor,type) in new (Control,string)[]{(line,"LineEdit"),(text,"TextEdit")})
        {
            theme.SetConstant("outline_size",type,3);
            theme.SetColor("font_outline_color",type,outline);
            var commands=editor.DrawList().ToArray();
            CheckRun(commands);
            if(editor==text)
            {
                int background=Array.FindIndex(commands,c=>c.Color==overlay&&c.Rect==new Rect2(Vector2.Zero,text.Size));
                Check(background>0&&background<Array.FindIndex(commands,c=>c.Text?.Line=="placeholder"),
                    "TextEdit background overlay is drawn after panel and before text");
            }
            if(editor is LineEdit lineEdit)lineEdit.Text="example";
            else ((TextEdit)editor).Text="example";
            CheckRun(editor.DrawList(),"example");
            theme.SetColor("font_selected_color",type,new Color(0,0,1));
            editor.GrabFocus();
            if(editor is LineEdit focusedLine)focusedLine.Select(1,3);
            else ((TextEdit)editor).Select(0,1,0,3);
            var selected=editor.DrawList().Where(c=>c.Text?.Line=="example").ToArray();
            Check(selected.Length>2&&selected[0].Text!.Outline==3&&
                selected.Count(c=>c.Text!.Outline>0)==1&&selected.Any(c=>c.Color==new Color(0,0,1)),
                "selection tints fill without duplicating the shaped outline");
            var input=(ITextInputControl)editor;
            input.SetPreedit("IME",0,1);
            CheckRun(editor.DrawList(),"IME");
            input.SetPreedit("",0,0);
            editor.ReleaseFocus();
            editor.AddThemeConstantOverride("outline_size",0);
            Check(editor.DrawList().Count(c=>c.Text?.Line=="example")==1,
                "zero editor outline preserves fill without an outline pass");
            editor.AddThemeConstantOverride("outline_size",3);
            editor.AddThemeColorOverride("font_outline_color",Colors.Transparent);
            Check(editor.DrawList().Count(c=>c.Text?.Line=="example")==1,
                "transparent editor outline preserves fill without an outline pass");
        }
        Console.WriteLine("PASS editor background, shared editor outline and Separator base theme items");

        void CheckRun(IEnumerable<CanvasItem.Rectangle> commands,string value="placeholder")
        {
            var draws=commands.Where(c=>c.Text?.Line==value).ToArray();
            Check(draws is [var border,var fill] && border.Color==outline&&border.Text!.Outline==3&&fill.Text!.Outline==0
                &&border.Text.Baseline==fill.Text.Baseline&&border.Text.Width==fill.Text.Width,
                "editor outline precedes fill without changing baseline or width: "+value);
        }
    }
}
