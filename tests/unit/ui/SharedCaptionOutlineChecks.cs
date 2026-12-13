using Godot;

internal static partial class UnitChecks
{
    private static void SharedCaptionOutline()
    {
        var theme=new Theme {DefaultFont=new FontFile("",_=>(10,4),(text,_,_)=>text.Length*8)};
        using var scene=new SceneTree(_=>null){ViewportSize=new(240,160)};
        var root=new Control {Theme=theme};
        var tabs=new TabBar{Size=new(200,35)};
        tabs.AddTab("Tab");
        var pages=new TabContainer{Size=new(200,100)};
        pages.AddChild(new Control{Name="Page"});
        var tree=new Tree{Size=new(210,120),Columns=1,ColumnTitlesVisible=true};
        tree.SetColumnTitle(0,"Header");
        tree.CreateItem().SetText(0,"Cell");
        var list=new ItemList{Size=new(210,90)};
        var icon=new Texture2D("icon",8,8);
        int row=list.AddItem("Row",icon);
        list.SetItemDisabled(row,true);
        foreach(var control in new Control[]{tabs,pages,tree,list})
        {
            root.AddChild(control);
            control.AddThemeColorOverride("font_outline_color",Colors.Magenta);
            control.AddThemeConstantOverride("outline_size",2);
        }
        scene.Start(root);
        Expect(tabs,"Tab");
        Expect(pages,"Page");
        Expect(tree,"Header");
        Expect(tree,"Cell");
        Expect(list,"Row");
        Check(list.DrawList().Any(c=>c.Texture==icon&&c.Color.A==.5f),"disabled list row dims its icon");
        Console.WriteLine("PASS tab, list and Tree captions share clipped outline and fill geometry");

        static void Expect(Control owner,string text)
        {
            var calls=owner.DrawList().Where(c=>c.Text?.Line==text).ToArray();
            Check(calls is [var outline,var fill]&&outline.Text!.Outline==2&&outline.Color==Colors.Magenta&&
                fill.Text!.Outline==0&&outline.Text.Baseline==fill.Text.Baseline&&outline.Text.Width==fill.Text.Width&&
                outline.Text.PreserveSubpixelX==fill.Text.PreserveSubpixelX,owner.GetType().Name+" caption: "+text);
        }
    }
}
