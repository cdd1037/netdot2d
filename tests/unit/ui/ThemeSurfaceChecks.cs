using Godot;

internal static partial class UnitChecks
{
    private static void ThemedSurfaces()
    {
        using var scene=new SceneTree(_=>null){ViewportSize=new(420,300)};
        var ink=new Color(1,0,1);
        var paper=new Theme {DefaultFont=new FontFile("",_=>(10,4),(text,_,_)=>text.Length*8)};
        var style=new StyleBoxFlat{BgColor=ink,ContentMarginLeft=17,ContentMarginTop=13,ContentMarginRight=19,ContentMarginBottom=15};
        var plain=new StyleBoxFlat{BgColor=new Color(0,0,1)};
        paper.SetStylebox("panel","AcceptDialog",style);
        paper.SetConstant("buttons_min_width","AcceptDialog",123);
        paper.SetConstant("buttons_min_height","AcceptDialog",32);
        paper.SetStylebox("panel","PopupPanel",style);
        paper.SetStylebox("panel","Panel",plain);
        paper.SetStylebox("panel","PopupMenu",plain);
        paper.SetStylebox("hover","PopupMenu",style);
        paper.SetColor("font_hover_color","PopupMenu",ink);
        paper.SetColor("font_disabled_color","PopupMenu",ink);
        paper.SetStylebox("panel","ItemList",style);
        paper.SetColor("font_disabled_color","ItemList",ink);
        var root=new Control{Theme=paper,Size=new(420,300)};
        var menuButton=new MenuButton{Size=new(150,20)};
        var menu=menuButton.GetPopup();
        menu.AddItem("Hover");menu.AddItem("Disabled");menu.SetItemDisabled(1,true);
        var dialog=new ConfirmationDialog();
        var popup=new PopupPanel();
        var content=new Control();
        popup.AddChild(content);
        var list=new ItemList{Size=new(150,100)};
        list.AddItem("Disabled");list.SetItemDisabled(0,true);
        var table=new Tree{Size=new(150,100)};
        using var pixels=Image.CreateEmpty(8,8,false,Image.Format.Rgba8);
        using var arrow=ImageTexture.CreateFromImage(pixels);
        paper.SetIcon("arrow","Tree",arrow);
        var branch=table.CreateItem();branch.SetText(0,"branch");
        table.CreateItem(branch).SetText(0,"leaf");
        var slider=new HSlider();
        slider.AddThemeIconOverride("grabber",arrow);
        slider.AddThemeConstantOverride("grabber_max_size",5);
        var progress=new ProgressBar{Size=new(100,25),Value=20};
        foreach(var node in new Node[]{menuButton,dialog,popup,list,table,slider,progress})root.AddChild(node);
        scene.Start(root);
        dialog.Show();
        Check(ReferenceEquals(dialog.GetThemeStylebox("panel"),style)&&
            ReferenceEquals(dialog.GetChildren(true).OfType<WindowPanel>().Single().PanelStyle,style),
            "confirmation inherits AcceptDialog panel rather than generic Panel");
        Check(dialog.GetOkButton().Size.X>=123&&dialog.GetOkButton().Size.Y>=32,
            "dialog button geometry uses AcceptDialog theme minima");
        dialog.Hide();
        popup.Popup(new(new(10,10),new(180,100)));
        Check(ReferenceEquals(popup.GetChildren(true).OfType<WindowPanel>().Single().PanelStyle,style),
            "PopupPanel background uses PopupPanel scope");
        Near(content.Position,new(27,23),"popup content respects themed insets");
        popup.Hide();
        menuButton.ShowPopup();
        Check(menu.IsPopupVisible,"show the menu before checking its draw list");
        var commands=menu.DrawList();
        Check(commands.Any(c=>c.Text?.Line=="Hover"&&c.Color==ink)&&
              commands.Any(c=>c.Text?.Line=="Disabled"&&c.Color==ink)&&
              commands.Any(c=>c.Text is null&&c.Color==ink),
            "popup's highlight and text use PopupMenu hover and disabled theme data");
        menu.Hide();
        Near(list.GetItemRect(0).Position,new(17,13),"ItemList row uses themed panel insets");
        Check(list.GetItemAtPosition(new(8,10),true)<0&&list.GetItemAtPosition(new(18,14),true)==0&&
            list.DrawList().Any(c=>c.Text?.Line=="Disabled"&&c.Color==ink),
            "ItemList hit area follows themed geometry and disabled ink");
        Check(table.DrawList().Any(c=>c.Texture==arrow),"Tree uses its themed fold indicator");
        Check(slider.GrabberAxis(arrow)==5,"slider hit geometry shares the fitted themed grabber size");
        progress.AddThemeColorOverride("font_color",ink);
        progress.AddThemeFontSizeOverride("font_size",13);
        progress.Value=64;
        Check(progress.DrawList().Any(c=>c.Text is {Line:"64%",Size:13}&&c.Color==ink),
            "script-created progress percentage reads live font size and tint");
        progress.Value=27;
        Check(progress.DrawList().Any(c=>c.Text?.Line=="27%"),"value changes redraw themed progress text");
        Console.WriteLine("PASS dialog, menu, list, tree, slider and progress theme overrides");
    }
}
