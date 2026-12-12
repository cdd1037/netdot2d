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
    private static void ThemedScrollSeparatorsAndText()
    {
        var paper=new Theme {DefaultFont=new FontFile("",_=>(10,4),(text,_,_)=>text.Length*8)};
        var selected=new Color(0,1,1);
        var pressed=new Color(1,0,1);
        var normal=new Color(0,1,0);
        var leftInk=new Color(1,0,0);
        var rightInk=new Color(0,0,1);
        var root=new Control {Theme=paper};
        using var scene=new SceneTree(_=>null){ViewportSize=new(500,350)};
        var scroll=new ScrollContainer{Size=new(120,100),DrawFocusBorder=true,VerticalScrollMode=ScrollContainer.ScrollMode.ShowAlways};
        var item=new Button{CustomMinimumSize=new(40,150),FocusMode=Control.FocusModeEnum.All};
        scroll.AddChild(item);
        scroll.AddThemeStyleboxOverride("panel",new StyleBoxFlat{ContentMarginLeft=9,ContentMarginTop=7,ContentMarginRight=5,ContentMarginBottom=3});
        scroll.AddThemeStyleboxOverride("focus",new StyleBoxEmpty{ContentMarginLeft=12});
        scroll.AddThemeConstantOverride("scrollbar_margin_right",2);
        var selector=new MenuButton{Position=new(180,0),Size=new(140,20)};
        var menu=selector.GetPopup();
        menu.AddSeparator("Group");
        menu.AddItem("Item");
        menu.AddThemeStyleboxOverride("labeled_separator_left",new StyleBoxFlat {BgColor=leftInk,ContentMarginTop=2});
        menu.AddThemeStyleboxOverride("labeled_separator_right",new StyleBoxFlat {BgColor=rightInk,ContentMarginTop=2});
        menu.AddThemeColorOverride("font_separator_color",selected);
        var line=new LineEdit{Text="office",Size=new(120,24)};
        var multi=new TextEdit{Text="office",Size=new(130,60)};
        using var pix=Image.CreateEmpty(8,8,false,Image.Format.Rgba8);
        using var icon=ImageTexture.CreateFromImage(pix);
        line.ClearButtonEnabled=true;
        line.AddThemeIconOverride("clear",icon);
        line.AddThemeColorOverride("clear_button_color",normal);
        line.AddThemeColorOverride("clear_button_color_pressed",pressed);
        line.AddThemeColorOverride("font_selected_color",selected);
        multi.AddThemeColorOverride("font_selected_color",selected);
        foreach(var child in new Control[]{scroll,selector,line,multi})root.AddChild(child);
        scene.Start(root);
        var focus=new UiFocus([item,line,multi]);
        focus.Attach();scene.Root.FocusOwner=()=>focus.Focused;
        Layout2D.Arrange(scene.Root,scene.ViewportSize);
        Near(item.Position,new(12,7),"scroll child uses both panel and opted-in focus margins");
        Check(scroll.ViewRect.X==12&&scroll.ViewRect.Y==7&&scroll.BarRect(true).Right==118,
            "scroll drawing, clipping and themed scrollbar inset use the same viewport");
        item.GrabFocus();
        Check(scroll.DrawScrollFocus,"focused descendant enables ScrollContainer's opted-in theme border");
        selector.ShowPopup();
        var drawn=menu.DrawList();
        Check(drawn.Any(c=>c.Text?.Line=="Group"&&c.Color==selected)&&drawn.Any(c=>c.Color==leftInk)&&
            drawn.Any(c=>c.Color==rightInk),"labeled separator uses both styles and the themed font color");
        menu.Hide();
        line.GrabFocus();line.Select(1,3);
        var lineCalls=line.DrawList();
        Check(lineCalls.Count(c=>c.Color==selected&&c.Text?.Line=="office")==1&&line.DrawClips?.Count==3&&
            lineCalls.Any(c=>c.Texture==icon&&c.Color==normal),"LineEdit preserves shaping and uses normal clear tint");
        var clearAt=new Vector2(111,12);
        Check(line.BeginClearPress(clearAt)&&line.Text=="office"&&line.DrawList().Any(c=>c.Texture==icon&&c.Color==pressed),
            "clear button shows pressed tint without committing on pointer down");
        line.UpdateClearPress(new(2,2));line.EndClearPress(new(2,2),true);
        Check(line.Text=="office","releasing a clear press outside does not erase text");
        Check(line.BeginClearPress(clearAt),"clear can be pressed again");
        line.EndClearPress(clearAt,true);
        Check(line.Text.Length==0,"release inside commits clearing");
        multi.GrabFocus();multi.Select(0,1,0,3);
        var multiCalls=multi.DrawList();
        Check(multiCalls.Count(c=>c.Color==selected&&c.Text?.Line=="office")==1&&multi.DrawClips?.Count==3,
            "TextEdit recolors the selected part without changing the shaped run");
        Console.WriteLine("PASS scroller theme geometry, labeled menu separators and editable text state colors");
    }
}
