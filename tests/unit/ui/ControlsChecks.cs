using Godot;

internal static partial class UnitChecks
{
    private static void PopupSeparatorRows()
    {
        using var tree=new SceneTree(_=>null){ViewportSize=new(240,120)};
        var menu=new MenuButton{Text="File",Size=new(60,20)};
        tree.Start(menu);
        var popup=menu.GetPopup();
        popup.AddThemeConstantOverride("v_separation",4);
        popup.AddItem("Read",10);
        popup.AddSeparator();
        popup.AddItem("Save",20);
        popup.AddSeparator("Section");
        popup.AddItem("Exit",30);
        menu.ShowPopup();

        var first=popup.GetItemRect(0);
        var separator=popup.GetItemRect(1);
        var below=popup.GetItemRect(2);
        Check(separator.Size.Y==5&&first.End.Y==separator.Position.Y&&separator.End.Y==below.Position.Y,
            "empty popup separator occupies only a line and spacing");
        Check(popup.GetItemRect(3).Size.Y==first.Size.Y,"labeled separators leave room for text");
        Check(popup.GetItemAtPosition(below.GetCenter(),true)==2,"popup hit testing follows compact rows");
        popup.SetFocusedItem(0);
        popup._GuiInput(new InputEventKey {Keycode=Key.Down,Pressed=true});
        Check(popup.IsSelected(2),"keyboard navigation skips the compact separator");
        long activated=-1;
        popup.IdPressed+=id=>activated=id;
        popup._GuiInput(new InputEventMouseButton {Position=below.GetCenter(),ButtonIndex=MouseButton.Left,Pressed=true});
        Check(activated==-1&&popup.IsPopupVisible,"press highlights without activating a popup item");
        popup._GuiInput(new InputEventMouseButton {Position=below.GetCenter(),ButtonIndex=MouseButton.Left,Pressed=false});
        Check(activated==20&&!popup.IsPopupVisible,"click below compact separator activates the correct ID");
        menu.ShowPopup();
        popup.Size=new(popup.Size.X,34);
        popup.SetFocusedItem(4);
        float scroll=(float)popup.GetVScrollBar().Value;
        var last=popup.GetItemRect(4);
        Check(scroll>0&&popup.GetItemAtPosition(last.GetCenter()-new Vector2(0,scroll),true)==4,
            "scroll and hit-test use the same row offsets with separators");
        popup.Hide();
        popup.RemoveItem(1);
        Check(popup.GetItemRect(1).Position.Y==first.End.Y,"removing the separator updates row offsets");
        Console.WriteLine("PASS PopupMenu compact separator rows, mouse and keyboard");
    }

    private static void ContainerMinimumQueries()
    {
        using var tree=new SceneTree(_=>null);
        var parent=new Control();
        tree.Start(parent);
        static Control AddChild(Control container,float x,float y)
        {
            var child=new ColorRect{CustomMinimumSize=new(x,y)};
            container.AddChild(child);
            return child;
        }

        var margin=new MarginContainer{MarginLeft=2,MarginRight=3,MarginTop=4,MarginBottom=5,CustomMinimumSize=new(50,1)};
        parent.AddChild(margin);
        var inside=AddChild(margin,11,7);
        Near(margin.GetMinimumSize(),new(16,16),"margin minimum includes child and all four margins");
        Near(margin.GetCombinedMinimumSize(),new(50,16),"only the combined query includes the custom minimum");
        parent.Hide();
        Near(margin.GetMinimumSize(),new(16,16),"hidden ancestor does not change the raw minimum");
        parent.Show();
        inside.Hide();
        Near(margin.GetMinimumSize(),new(5,9),"hidden child does not contribute to margin minimum");

        var panel=new PanelContainer();
        parent.AddChild(panel);
        panel.AddThemeStyleboxOverride("panel",new StyleBoxFlat
        {ContentMarginLeft=1,ContentMarginRight=4,ContentMarginTop=2,ContentMarginBottom=6});
        AddChild(panel,11,7);
        Near(panel.GetMinimumSize(),new(16,15),"panel minimum includes theme content margins");

        var grid=new GridContainer{Columns=2,HSeparation=3,VSeparation=5};
        parent.AddChild(grid);
        AddChild(grid,11,7);
        var middle=AddChild(grid,7,13);
        var last=AddChild(grid,19,3);
        Near(grid.GetMinimumSize(),new(29,21),"grid minimum measures tracks and separation");
        Layout2D.Arrange(tree.Root,new(100,60));
        Near(last.Position,new(0,18),"grid lays out the second row at its measured height");
        middle.Hide();
        Near(grid.GetMinimumSize(),new(33,7),"grid minimum tracks visible children after reflow");
        Layout2D.Arrange(tree.Root,new(100,60));
        Near(last.Position,new(14,0),"grid reflows after hiding a child");
        Console.WriteLine("PASS direct container minima match layout and visibility");
    }

    private static void FractionalGridTracks()
    {
        using var tree=new SceneTree(_=>null);
        var grid=new GridContainer{Columns=2,HSeparation=3,VSeparation=5};
        var first=new ColorRect{CustomMinimumSize=new(11.75f,7.125f)};
        var second=new ColorRect{CustomMinimumSize=new(7,13.9f)};
        var third=new ColorRect{CustomMinimumSize=new(19.125f,3)};
        var fourth=new ColorRect{CustomMinimumSize=new(7.125f,3.9f)};
        Control[] cells=[first,second,third,fourth];
        foreach(var child in cells)grid.AddChild(child);
        tree.Start(grid);

        Layout2D.Arrange(tree.Root,new(100,60));
        Near(grid.GetMinimumSize(),new(29,21),"fractional grid reports truncated track minima");
        Near(grid.Size,new(29,21),"minimum-sized grid uses the reported minimum");
        Near(first.Size,new(20,14),"arranged grid rounds child tracks upward");
        Near(fourth.Position,new(23,19),"arranged grid uses rounded tracks before applying separation");
        Near(fourth.Size,new(8,4),"arrangement does not undersize a fractional child");

        foreach(var child in cells)
        {
            child.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;
            child.SizeFlagsVertical=Control.SizeFlags.ExpandFill;
        }
        grid.Size=new(50,40);
        Layout2D.Arrange(tree.Root,new(100,60));
        Near(first.Size,new(24,18),"arrangement still distributes expanded track space");
        Near(fourth.Position,new(27,23),"expanded grid uses previous track and separator");
        Near(fourth.Size,new(23,17),"last track receives remaining space");
        Console.WriteLine("PASS fractional grid minima and rounded child tracks");
    }

    private static void CenterContainerLayout()
    {
        using var tree=new SceneTree(_=>null);
        var center=new CenterContainer{Size=new(100,60)};
        var child=new ColorRect{CustomMinimumSize=new(11,7)};
        center.AddChild(child);
        tree.Start(center);
        Layout2D.Arrange(tree.Root,new(100,60));
        Near(child.Position,new(44,26),"center container rounds child position down");

        long revision=Control.LayoutRevision;
        center.UseTopLeft=true;
        Check(Control.LayoutRevision!=revision,"changing the center origin invalidates frame layout");
        Check(center.GetMinimumSize()==Vector2.Zero,"top-left origin has no intrinsic minimum");
        Layout2D.Arrange(tree.Root,new(100,60));
        Near(child.Position,new(-6,-4),"odd-sized child centers about the origin");
        revision=Control.LayoutRevision;
        center.UseTopLeft=true;
        Check(Control.LayoutRevision==revision,"unmodified origin leaves frame layout cached");

        center.UseTopLeft=false;
        Near(center.GetMinimumSize(),new(11,7),"center container reports child minimum");
        Layout2D.Arrange(tree.Root,new(100,60));
        Near(child.Position,new(44,26),"changing back restores the center position");
        Console.WriteLine("PASS CenterContainer origin changes update layout and minimum size");
    }

    private static void ThemeScopesAndSlider()
    {
        using(var tree=new SceneTree(_=>null))
        {
            var outer=new Theme();
            outer.SetTypeVariation("Dense","Accent");
            outer.SetTypeVariation("Accent","Button");
            outer.SetConstant("marker","Accent",28);
            outer.SetConstant("marker","Control",17);
            outer.SetConstant("marker","Label",82);
            var inner=new Theme();
            inner.SetConstant("marker","Button",11);
            tree.ProjectTheme=new Theme();
            tree.ProjectTheme.SetConstant("marker","Button",7);
            var baseControl=new Control{Theme=outer};
            var scope=new Control{Theme=inner};
            baseControl.AddChild(scope);
            var target=new ThemedProbe{ThemeTypeVariation="Dense"};
            scope.AddChild(target);
            var gap=new Node2D();
            scope.AddChild(gap);
            var isolated=new Button{ThemeTypeVariation="Dense"};
            gap.AddChild(isolated);
            tree.Start(baseControl);
            Check(target.GetThemeConstant("marker")==11,"nearer native theme precedes ancestor variation");
            scope.Theme=null;
            Check(target.GetThemeConstant("marker","Dense")==28,"variation chain from native class of C# subclass");
            target.AddThemeConstantOverride("marker",33);
            Check(target.GetThemeConstant("marker")==33&&target.GetThemeConstant("marker","Label")==82,
                "local override applies only to own native scope");
            target.RemoveThemeConstantOverride("marker");
            Check(isolated.GetThemeConstant("marker")==7,"non-control boundary falls back to project theme");
            outer.ClearTypeVariation("Dense");
            Check(target.GetThemeConstant("marker")==17,"undefined variation falls back to native base type");
            bool rejected=false;
            try{outer.SetTypeVariation("Button","Accent");}catch(ArgumentException){rejected=true;}
            Check(rejected,"cyclic theme variation rejected");
        }
        Console.WriteLine("PASS ordered theme scopes, native script base, variation chains and project fallback");
        {
            var slider=new HSlider{Size=new(100,20),Position=new(14,10),Scale=new(2,2),
                CenterGrabber=false,GrabberSpan=12,MinValue=0,MaxValue=100,Step=0};
            var transform=slider.GetGlobalTransformWithCanvas();
            var down=transform*new Vector2(50,10);
            slider.BeginDrag(down.X,down.Y);
            Check(Math.Abs(slider.Value-50)<.001,"scaled slider click maps to local axis");
            var moved=transform*new Vector2(72,10);
            slider.MoveDrag(moved.X,moved.Y);
            Check(Math.Abs(slider.Value-75)<.001,"scaled slider drag uses consistent travel");
        }
        Console.WriteLine("PASS scaled slider click and drag remain in the local axis");
    }

    private static void ThemedControlMinimums()
    {
        static StyleBoxFlat Box(float x,float y)=>new() {
            ContentMarginLeft=x/2,ContentMarginRight=x/2,ContentMarginTop=y/2,ContentMarginBottom=y/2 };
        var font=new FontFile("metrics",size=>(size*.75f,size*.25f),(text,size,_)=>text.Length*size*.5f);
        var theme=new Theme{DefaultFont=font,DefaultFontSize=20};
        using var scene=new SceneTree(_=>null){ViewportSize=new(640,460)};
        var root=new VBoxContainer{Theme=theme};
        var bar=new HBoxContainer{Separation=0};
        var menu=new MenuButton{Text="File",Alignment=HorizontalAlignment.Left};
        var menuStyle=Box(12,0);menu.AddThemeStyleboxOverride("normal",menuStyle);
        var normal=new Button{Text="B",Icon=new Texture2D("button-icon",11,27)};
        var option=new OptionButton();
        option.AddThemeStyleboxOverride("normal",Box(10,6));
        option.AddThemeIconOverride("arrow",new Texture2D("arrow",15,8));
        option.AddThemeConstantOverride("h_separation",5);
        option.AddItem("AA");option.AddIconItem(new Texture2D("item-icon",12,28),"LONG");
        var field=new LineEdit();
        field.AddThemeStyleboxOverride("normal",Box(10,6));
        field.AddThemeStyleboxOverride("read_only",Box(12,8));
        field.AddThemeConstantOverride("minimum_character_width",3);
        field.AddThemeIconOverride("clear",new Texture2D("clear",18,28));
        var edit=new TextEdit();
        edit.AddThemeStyleboxOverride("normal",Box(10,6));
        edit.AddThemeStyleboxOverride("read_only",Box(12,8));
        var spin=new SpinBox();
        spin.AddThemeConstantOverride("buttons_width",12);
        spin.AddThemeConstantOverride("field_and_buttons_separation",3);
        spin.AddThemeIconOverride("up",new Texture2D("up",26,10));
        var outline=new Tree{ColumnTitlesVisible=true};
        outline.AddThemeStyleboxOverride("title_button_normal",Box(4,8));
        outline.AddThemeFontSizeOverride("title_button_font_size",30);
        outline.AddThemeStyleboxOverride("panel",Box(4,6));
        bar.AddChild(menu);
        foreach(var child in new Control[]{bar,normal,option,field,edit,spin,outline})root.AddChild(child);
        scene.Start(root);
        Near(menu.GetCombinedMinimumSize(),new(52,20),"menu measures caption and explicit zero vertical margins");
        Near(bar.GetCombinedMinimumSize(),new(52,20),"menu minimum propagates to container");
        menu.AddThemeFontSizeOverride("font_size",24);
        menuStyle.ContentMarginTop=3;
        Near(bar.GetCombinedMinimumSize(),new(60,27),"menu relayout on font and live style changes");
        Near(normal.GetCombinedMinimumSize(),new(25,27),"icon and inline caption use maximum height and include their horizontal gap");
        Near(option.GetCombinedMinimumSize(),new(87,34),"option uses longest item with its icon and arrow");
        option.FitToLongestItem=false;
        Near(option.GetCombinedMinimumSize(),new(50,26),"option can size just its selected item");
        option.SetItemText(0,"AAA");
        Near(option.GetCombinedMinimumSize(),new(60,26),"changing selected caption updates a non-fitting option");
        Near(field.GetCombinedMinimumSize(),new(42,28),"single-line min uses W, character width and bigger style");
        field.ClearButtonEnabled=true;
        Near(field.GetCombinedMinimumSize(),new(60,36),"clear button contributes its actual theme icon size");
        Near(edit.GetCombinedMinimumSize(),new(10,6),"multiline edit uses editable style minimum");
        edit.Editable=false;
        Near(edit.GetCombinedMinimumSize(),new(12,8),"read-only multiline edit uses read-only style minimum");
        Near(spin.GetCombinedMinimumSize()-spin.GetLineEdit().GetCombinedMinimumSize(),new(29,0),"spin reserves actual icon width and theme gap");
        Near(outline.GetCombinedMinimumSize(),new(12,52),"tree minimum includes title font, title style, panel and rails");
        outline.ColumnTitlesVisible=false;
        Near(outline.GetCombinedMinimumSize(),new(12,14),"hidden title doesn't consume header height");
        Console.WriteLine("PASS themed toolbar, options, text editors, spin arrows and Tree minimum sizes");
        OptionPopupMinimumWidth();
    }

    private static void OptionPopupMinimumWidth()
    {
        using var scene=new SceneTree(_=>null){ViewportSize=new(300,200)};
        var root=new Control{Size=new(300,200),Theme=new Theme{
            DefaultFont=new FontFile("option metrics",s=>(s,0),(text,s,_)=>text.Length*s/2f),DefaultFontSize=20}};
        var row=new HBoxContainer();
        var option=new OptionButton();
        var popup=option.GetPopup();
        popup.AddThemeStyleboxOverride("panel",new StyleBoxFlat{ContentMarginLeft=10,ContentMarginRight=8});
        popup.AddThemeConstantOverride("item_start_padding",9);
        popup.AddThemeConstantOverride("item_end_padding",13);
        option.AddItem("AA");
        option.AddItem("LONGEST!");
        root.AddChild(row);row.AddChild(option);scene.Start(root);
        Check(row.GetCombinedMinimumSize().X==120,"option fit preserves the menu minimum with both themed insets");
        option.FitToLongestItem=false;
        Check(option.GetCombinedMinimumSize().X==43,"without fit, option width depends only on selected content");
        Layout2D.Arrange(scene.Root,scene.ViewportSize);
        option.ShowPopup();
        Check(popup.IsPopupVisible&&popup.Size.X==120,"opening the menu measures its theme separately from the button");
        var label=popup.DrawList().Single(command=>command.Text?.Line=="LONGEST!").Text!;
        Check(label.Baseline.X==19&&label.Width==80,"menu measurement leaves room for the complete label");
        scene.NotifyApplicationFocus(false);
        Check(!popup.IsPopupVisible&&!option.ButtonPressed,"deactivating the app closes and unlatches the option popup");
        option.FitToLongestItem=true;
        Check(row.GetCombinedMinimumSize().X==120,"row caches the restored option minimum");
        option.RemoveItem(1);
        Check(row.GetCombinedMinimumSize().X==60,"removing the non-selected longest item invalidates the container minimum");
        Console.WriteLine("PASS OptionButton popup minimum, theme padding and remove-item relayout");
    }

    private static void ButtonStateMargins()
    {
        using var scene=new SceneTree(_=>null){ViewportSize=new(160,70)};
        var bar=new HBoxContainer{Separation=0};
        var button=new MenuButton{ToggleMode=true};
        var sibling=new Control{CustomMinimumSize=new(1,1)};
        static StyleBoxFlat Margins(float left,float right)=>new()
            {ContentMarginLeft=left,ContentMarginRight=right,ContentMarginTop=0,ContentMarginBottom=0};
        button.AddThemeStyleboxOverride("normal",Margins(10,2));
        button.AddThemeStyleboxOverride("hover",Margins(2,10));
        foreach(string key in new[]{"disabled","pressed","hover_pressed"})
            button.AddThemeStyleboxOverride(key,Margins(3,3));
        bar.AddChild(button);bar.AddChild(sibling);scene.Start(bar);
        void Layout(float width,float left,string state)
        {
            Layout2D.Arrange(scene.Root,scene.ViewportSize);
            Near(button.GetMinimumSize(),new(width,0),state+" minimum");
            Check(sibling.Position.X==width,state+" sibling position");
            Check(button.ButtonContentArea(default).Position.X==left,state+" caption alignment");
        }
        Layout(12,10,"current normal");
        button.NotifyMouseOver(true);Layout(12,2,"current hover");
        long revision=Control.LayoutRevision;
        button.SetPressedNoSignal(true);Check(Control.LayoutRevision!=revision,"state change requests layout");
        Layout(6,3,"current hover pressed");
        button.Disabled=true;Layout(6,3,"current disabled");
        button.AddThemeConstantOverride("align_to_largest_stylebox",1);
        Layout(20,10,"largest disabled");
        button.Disabled=false;button.SetPressedNoSignal(false);
        Layout(20,10,"largest hover");
        button.NotifyMouseOver(false);Layout(20,10,"largest normal");
        Console.WriteLine("PASS button state and largest per-side margins for matching layout and paint");
    }

    private static void SourceDialogControls()
    {
        using var tree=new SceneTree(_=>null);
        var theme=new Theme{DefaultFontSize=22};
        var style=new StyleBoxFlat();
        theme.SetStylebox("panel","Panel",style);
        theme.SetConstant("marker","Control",2);
        using var glyph=new ImageTexture();
        theme.SetIcon("radio_checked","CheckBox",glyph);
        var copy=theme.Duplicate();
        Check(ReferenceEquals(copy.GetIcon("radio_checked","CheckBox"),glyph),"theme icon can be reused by another control");
        copy.SetIcon("radio_checked","CheckBox",null);
        Check(copy.GetIcon("radio_checked","CheckBox") is null&&ReferenceEquals(theme.GetIcon("radio_checked","CheckBox"),glyph),
            "removing the copied icon leaves the template untouched");
        copy.SetConstant("marker","Control",8);
        Check(theme.GetConstant("marker","Control")==2&&ReferenceEquals(copy.GetStylebox("panel","Panel"),style),
            "shallow theme copies tables and shares style resources");
        var root=new Control{Theme=copy};
        var btn=new Button{FocusMode=Control.FocusModeEnum.All,CustomMinimumSize=new(40,20)};
        root.AddChild(btn);
        tree.Start(root);
        root.Size=new(240,120);
        btn.Size=new(70,40);
        btn.ResetSize();
        btn.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight,Control.LayoutPresetMode.KeepSize,5);
        Near(btn.Position,new(195,5),"top right preset follows parent width");
        Near(btn.Size,new(40,20),"reset size uses combined minimum");
        btn.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center,Control.LayoutPresetMode.KeepSize);
        Near(btn.Position,new(100,50),"center preset centers the existing size");
        btn.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight,Control.LayoutPresetMode.KeepSize,5);
        Near(btn.Position,new(195,95),"bottom right preset follows both parent edges");
        btn.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide,Control.LayoutPresetMode.KeepSize,5);
        Near(btn.Position,new(5,5),"top-wide starts at the upper margin");
        Near(btn.Size,new(230,20),"top-wide stretches across both horizontal margins");
        var template=new HBoxContainer();
        template.AddChild(new ColorRect{Color=Colors.Gray,CustomMinimumSize=new(1,0)});
        var clone=template.Duplicate(0);
        Check(clone.GetChild<ColorRect>(0) is {Color:var divider,CustomMinimumSize:var dividerSize}
            &&divider==Colors.Gray&&dividerSize==new Vector2(1,0),"visual duplication preserves a colored separator");
        var focus=new UiFocus([btn]);
        focus.Attach();
        btn.GrabFocus(hideFocus:true);
        Check(btn.HasFocus()&&!btn.HasVisibleFocus(),"hidden focus still owns input");
        btn.GrabFocus();
        Check(btn.HasVisibleFocus()&&btn.GetThemeDefaultFontSize()==22,"focus indicator can be restored");
        var choice=new OptionButton();
        choice.AddItem("one",4);choice.AddItem("two",9);
        Check(choice.GetItemIndex(9)==1&&choice.GetItemIndex(8)==-1,"option indexes use id");
        Console.WriteLine("PASS source dialog focus, theme copying, layout and option IDs");
    }

    private static void SystemFontSubpixelMode()
    {
        var font=new SystemFont();
        Check(font.SubpixelPositioning==TextServer.SubpixelPositioning.Auto,"system font uses automatic subpixel positioning");
        font.SubpixelPositioning=TextServer.SubpixelPositioning.OneHalf;
        Check(font.SubpixelPositioning==TextServer.SubpixelPositioning.OneHalf,"system font supports half-pixel positioning");
        font.SubpixelPositioning=TextServer.SubpixelPositioning.Disabled;
        Check(font.SubpixelPositioning==TextServer.SubpixelPositioning.Disabled,"system font can disable subpixel positioning");
        Console.WriteLine("PASS system font subpixel mode defaults and overrides");
    }

    private static void ThemedScrollbars()
    {
        using var tree=new SceneTree(_=>null){ViewportSize=new(240,200)};
        var theme=new Theme();
        var style=new StyleBoxFlat{ContentMarginLeft=7,ContentMarginRight=7,BgColor=new(.2f,.4f,.6f,.5f)};
        theme.SetStylebox("scroll","VScrollBar",style);
        theme.SetConstant("padding_left","VScrollBar",2);
        theme.SetConstant("padding_right","VScrollBar",1);
        var root=new Control{Theme=theme,Size=new(240,200)};
        var container=new ScrollContainer{Size=new(100,70)};
        container.AddChild(new Control{CustomMinimumSize=new(50,120)});
        var list=new ItemList{Size=new(100,70)};
        var rich=new RichTextLabel{Size=new(100,70),Text=string.Join('\n',Enumerable.Repeat("abc",10))};
        var grid=new Tree{Size=new(100,70)};
        var menu=new MenuButton{Size=new(100,20)};
        root.AddChild(container);root.AddChild(list);root.AddChild(rich);root.AddChild(grid);root.AddChild(menu);tree.Start(root);
        var branch=grid.CreateItem();
        for(int i=0;i<10;i++){list.AddItem("item");grid.CreateItem(branch);menu.GetPopup().AddItem("item");}
        Layout2D.Arrange(tree.Root,tree.ViewportSize);
        grid.GetScroll();
        var treeBar=grid.GetChildren(includeInternal:true).OfType<VScrollBar>().Single();
        menu.ShowPopup();
        foreach(var bar in new[]{container.GetVScrollBar(),list.GetVScrollBar(),rich.GetVScrollBar(),treeBar,menu.GetPopup().GetVScrollBar()})
        {
            Check(bar.Visible&&bar.Size.X==17&&ReferenceEquals(bar.StyleOverride("scroll"),style),"nested scrollbar shares themed width and track");
            Check(bar.GetCombinedMinimumSize().X==17,"scrollbar minimum honors asymmetric padding");
        }
        treeBar.Value=32;
        Check(grid.GetScroll().Y==32,"Tree uses the themed scrollbar value");
        var defaultBar=new VScrollBar{Size=new(8,680),MaxValue=960,Page=680,Value=280};
        Check(defaultBar.TrackArea==672&&defaultBar.GrabberStart==196&&
            defaultBar.GrabberLength==484&&
            defaultBar.GetCombinedMinimumSize()==new Vector2(8,8),
            "default scrollbar shape, range and translucent track");
        Console.WriteLine("PASS themed scrollbar defaults and nested controls");
    }

    private static void ScrollClips()
    {
        using(var tree=new SceneTree(_=>null))
        {
            var scroll=new ScrollContainer
            {
                HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled,
                VerticalScrollMode=ScrollContainer.ScrollMode.ShowNever,
                Offsets=[20,10,100,80],
                FollowFocus=true
            };
            var content=new Control{CustomMinimumSize=new(60,160),HorizontalFlags=3};
            var inner=new Control{ClipContents=true,Offsets=[0,70,40,110]};
            var button=new Button{Offsets=[-5,-10,55,50]};
            tree.Start(scroll);scroll.AddChild(content);content.AddChild(inner);inner.AddChild(button);
            Layout2D.Arrange(tree.Root,new(320,200));
            Check(!scroll.GetVScrollBar().Visible&&scroll.GetVScrollBar().Page==70,"hidden scrollbar retains content page");
            Check(scroll.ScrollWheel(0,-1,false),"hidden vertical scrollbar scrolls");
            scroll.ScrollVertical=65;
            Check(content.Position.Y==-65&&button.AncestorClip()==new UiRect(20,15,40,40),"composed clipping follows scroll");
            Check(!button.HasVisiblePoint(18,25)&&button.HasVisiblePoint(25,25),"clipped input geometry");
            var preview=new Node2D();
            var sprite=new Sprite2D();
            inner.AddChild(preview);preview.AddChild(sprite);
            Check(preview.AncestorClip()==new UiRect(20,15,40,40)&&sprite.AncestorClip()==preview.AncestorClip(),
                "Node2D and Sprite2D inherit the clipped bounds across mixed canvas ancestry");
            var layer=new CanvasLayer();
            var overlay=new Node2D();
            preview.AddChild(layer);layer.AddChild(overlay);
            Check(overlay.AncestorClip() is null,"a new canvas layer does not inherit the preceding clip");
            scroll.ScrollVertical=int.MaxValue;Check(scroll.ScrollVertical==90,"vertical scroll clamps to content");
        }
        Console.WriteLine("PASS hidden scrollbar, bounds clamping and nested input/render clip");
    }

    private static void ScriptGeometry()
    {
        Check(Mathf.Round(42.5f)==42&&Mathf.Round(43.5f)==44&&Mathf.Round(-42.5f)==-42&&Mathf.Round(-43.5f)==-44,
            "GodotSharp float round uses the nearest even integer for both signs");
        Check(Mathf.Round(42.5)==42&&Mathf.Round(-43.5)==-44&&
            Mathf.Round(Math.BitDecrement(42.5))==42&&Mathf.Round(Math.BitIncrement(42.5))==43,
            "GodotSharp double rounding distinguishes exact midpoints from adjacent values");
        Check(Mathf.RoundToInt(42.5f)==42&&Mathf.RoundToInt(-42.5)==-42&&new Vector2(42.5f,-43.5f).Round()==new Vector2(42,-44),
            "GodotSharp integer and vector rounding use the same midpoint rule");
        using(var positioned=new SceneTree(_=>null){ViewportSize=new(160,100)})
        {
            var area=new Control{Offsets=[10,10,150,90]};
            var label=new Label{Anchors=[.5f,0,.5f,0],Offsets=[4,5,44,25]};
            area.AddChild(label);positioned.Start(area);
            Layout2D.Arrange(positioned.Root,positioned.ViewportSize);
            label.Position=new(18,19);label.Size=new(60,27);
            var settings=new LabelSettings{FontSize=16};
            label.LabelSettings=settings;
            long revision=Control.LayoutRevision;
            settings.FontSize=24;
            Check(Control.LayoutRevision>revision,"mutating shared LabelSettings invalidates layout");
            Layout2D.Arrange(positioned.Root,positioned.ViewportSize);
            Check(label.Position==new Vector2(18,19)&&label.Size==new Vector2(60,27),"script geometry survives layout");
        }
        Console.WriteLine("PASS script-authored Control geometry and invalidation of shared LabelSettings");
    }

    private static void WidgetsAndLayout()
    {
        using(var sheet=new Texture2D("nine-slice",20,10))
        using(var style=new StyleBoxTexture{Texture=sheet,TextureMarginLeft=2,TextureMarginRight=2,
            AxisStretchHorizontal=StyleBoxTexture.AxisStretchMode.Tile})
        {
            Check(style.GetMinimumSize()==new Vector2(4,0),"implicit margins follow decorative texture");
            style.ContentMarginLeft=1;
            Check(style.GetOffset()==new Vector2(1,0)&&style.GetMinimumSize()==new Vector2(3,0),"content margins independent of decoration");
            var (image,tile)=style.SliceRegions(new(0,0,21,10));
            Check(image==sheet&&tile.Count==4&&tile[2].Target==new Rect2(18,0,1,10)&&tile[2].Source==new Rect2(2,0,1,10),
                "partial tile keeps its source density");
        }
        Console.WriteLine("PASS nine-patch margin fallback and partial tile");
        using(var icon=new Texture2D("fixture",96,48))
        using(var chrome=new StyleBoxEmpty{ContentMarginLeft=8,ContentMarginRight=8,ContentMarginTop=4,ContentMarginBottom=4})
        {
            var iconButton=new Button{Icon=icon,ExpandIcon=true};
            iconButton.AddThemeConstantOverride("icon_max_width",64);
            iconButton.AddThemeStyleboxOverride("normal",chrome);
            iconButton.AddThemeColorOverride("icon_hover_color",Colors.Green);
            Check(iconButton.FitIcon(new(87,62))==new Vector2(64,32)&&
                iconButton.FitIcon(new(87,24))==new Vector2(48,24),"aspect-preserving icon fit and max width");
            Check(iconButton.StyleOverride("normal")==chrome&&iconButton.IconTint("hover")==Colors.Green&&
                iconButton.IconTint("disabled").A==.4f,"state style and icon modulation");
            iconButton.RemoveThemeConstantOverride("icon_max_width");
            iconButton.RemoveThemeStyleboxOverride("normal");
            iconButton.RemoveThemeColorOverride("icon_hover_color");
            Check(iconButton.FitIcon(new(87,62))==new Vector2(87,44)&&iconButton.StyleOverride("normal") is null&&
                iconButton.IconTint("hover")==Colors.White,"removing icon overrides restores defaults");
        }
        Console.WriteLine("PASS button icon fit and state overrides");
        using(var skinTexture=new Texture2D("fixture",16,6))
        using(var thumb=new ManagedStyleProbe(skinTexture){ContentMarginTop=6,ContentMarginBottom=6})
        using(var emptyIcon=new ImageTexture())
        {
            var bar=new VScrollBar{MaxValue=100,Page=20,Value=20,Size=new(16,132)};
            bar.AddThemeStyleboxOverride("scroll",new StyleBoxEmpty());
            bar.AddThemeStyleboxOverride("grabber",thumb);
            bar.AddThemeIconOverride("increment",emptyIcon);
            bar.AddThemeIconOverride("decrement",emptyIcon);
            Check(bar.Visible&&bar.TrackArea==120&&bar.GrabberStart==24&&bar.GrabberLength==36,"standalone scroll geometry");
            int draws=0;
            var destination=new Rect2(0,bar.GrabberStart,16,6);
            thumb.DrawCustom(destination,(texture,rect,source,tint,clip)=>
            {
                Check(texture==skinTexture&&rect==destination&&source==new Rect2(0,0,16,6)&&tint==Colors.White&&clip,
                    "managed StyleBox texture region");
                draws++;
            });
            Check(draws==1&&!thumb.Saved.IsValid,"managed StyleBox draw handle expires after callback");
        }
        Console.WriteLine("PASS standalone scrollbar geometry and managed StyleBox region");
        using(var editorTree=new SceneTree(_=>null))
        {
            var field=new LineEdit{Text="A😊e\u0301中",MaxLength=8};editorTree.Start(field);
            int changed=0;string? submitted=null;
            field.TextChanged+=_=>changed++;
            field.TextSubmitted+=s=>submitted=s;
            Check(field.GetPreviousCompositeCharacterColumn(4)==2&&field.GetNextCompositeCharacterColumn(2)==4,
                "line caret uses Unicode scalars and composite character boundaries");
            field.Select(1,2);field.CommitText("北");
            Check(field.Text=="A北e\u0301中"&&field.CaretColumn==2&&changed==1,"Unicode replacement emits one signal");
            field.CaretColumn=4;
            field.EditKey(new InputEventKey{Pressed=true,Keycode=Key.Backspace});
            editorTree.Flush();
            Check(field.Text=="A北中"&&field.CaretColumn==2&&changed==2,"backspace removes one composite character without duplicate deferred event");
            field.EditKey(new InputEventKey{Pressed=true,Keycode=Key.Enter});
            Check(submitted=="A北中","line submission");
            field.Text="静默";field.CaretColumn=2;field.InsertTextAtCaret("更新");
            Check(changed==2&&!field.HasSelection()&&field.Text=="静默更新","programmatic insert and set stay silent");
        }
        Console.WriteLine("PASS scalar caret, composite deletion, Unicode commit and LineEdit signals");
        using(var numberTree=new SceneTree(_=>null))
        {
            var spin=new SpinBox{MinValue=0,MaxValue=80,Value=20,Step=1,Format="%s px"};
            numberTree.Start(spin);
            var edit=spin.GetLineEdit();var changes=new List<double>();
            spin.ValueChanged+=changes.Add;
            Check(edit.Text=="20 px"&&edit.Parent==spin,"numeric control owns the inner LineEdit");
            edit.Text="14.7";spin.Apply();
            Check(spin.Value==15&&edit.Text=="15 px","Apply rounds to the configured step");
            edit.Text="invalid";spin.Apply();
            Check(spin.Value==15&&edit.Text=="15 px","invalid text reverts without emitting");
            spin.SetValueNoSignal(71);
            Check(edit.Text=="71 px"&&changes.SequenceEqual(new[]{15.0}),"silent range update synchronizes text");
            spin.UpdateOnTextChanged=true;
            edit.SelectAll();edit.CommitText("999");
            Check(spin.Value==80&&changes.SequenceEqual(new[]{15.0,80.0}),"live typing obeys max range");
            spin.Format="";
            spin.Suffix="%";
            edit.EditKey(new InputEventKey{Pressed=true,Keycode=Key.Enter});
            Check(edit.Text=="80 %","suffix appears when the value is not being edited");
            spin.Format="%s units";
            Check(edit.Text=="80 units","an explicit format takes precedence over the suffix");
        }
        Console.WriteLine("PASS SpinBox range, dirty input, suffix, silent synchronization and live clamp");
        using(var listTree=new SceneTree(_=>null))
        {
            var list=new ItemList{Size=new(100,62),SelectMode=ItemList.SelectModeEnum.Toggle};
            listTree.Start(list);
            var toggled=new List<(long,bool)>();list.MultiSelected+=(i,on)=>toggled.Add((i,on));
            for(int i=0;i<7;i++)
            {
                int index=list.AddItem($"Entry {i}");
                list.SetItemMetadata(index,index==0?(Variant)"source-id":index+100);
            }
            Check(list.GetItemMetadata(0).AsString()=="source-id"&&list.GetItemMetadata(1).AsInt32()==101&&
                list.GetItemMetadata(1).VariantType==Variant.Type.Int,"stable typed row metadata");
            list.Select(1,false);Check(toggled.Count==0,"programmatic selection is silent");
            list._GuiInput(new InputEventMouseButton{Position=new(12,10),ButtonIndex=MouseButton.Left,Pressed=true});
            Check(list.GetSelectedItems().SequenceEqual(new[]{0,1})&&toggled.SequenceEqual(new[]{(0L,true)}),"toggle select");
            list._GuiInput(new InputEventMouseButton{Position=new(12,10),ButtonIndex=MouseButton.Left,Pressed=true});
            Check(list.GetSelectedItems().SequenceEqual(new[]{1})&&toggled.Last()==(0L,false),"toggle deselect");
            list.Select(6,false);list.EnsureCurrentIsVisible();
            Check(list.GetVScrollBar().Value>0&&list.GetItemAtPosition(new(12,54),true)==6,"scroll maintains row hit geometry");
            list.RemoveItem(0);
            Check(list.GetItemMetadata(0).AsInt32()==101&&list.GetSelectedItems().SequenceEqual(new[]{0,5}),"remove preserves item identity");
            list.Clear();Check(list.ItemCount==0&&!list.GetVScrollBar().Visible,"clear resets list and scroll");
        }
        Console.WriteLine("PASS list metadata, toggle selection, scrolling, and identity after removal");
        using(var optionTree=new SceneTree(_=>null){ViewportSize=new(300,180)})
        {
            var panel=new Control();var a1=new OptionButton{Size=new(120,30)};var a2=new OptionButton{Size=new(120,30)};
            panel.AddChild(a1);panel.AddChild(a2);optionTree.Start(panel);
            foreach(var field in new[]{a1,a2}){field.AddItem("one",101);field.AddItem("two",202);}
            int selected=0;a1.ItemSelected+=_=>selected++;
            a1.Select(1);Check(selected==0&&a1.GetSelectedId()==202,"programmatic selection is silent");
            a1.ShowPopup();Check(a1.GetPopup().IsPopupVisible&&optionTree.Root.GetChildCount()==2,"popup mounts above scene at viewport root");
            a2.ShowPopup();Check(!a1.GetPopup().IsPopupVisible&&a2.GetPopup().IsPopupVisible,"only one popup can own the window");
            a2.GetPopup()._Input(new InputEventKey{Pressed=true,Keycode=Key.Escape});
            Check(!a2.GetPopup().IsPopupVisible&&optionTree.Root.GetChildCount()==1,"escape unmounts popup");
            a1.ShowPopup();
            a1.GetPopup()._GuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=new(12,10)});
            a1.GetPopup()._GuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=new(12,10)});
            Check(a1.Selected==0&&selected==1&&!a1.GetPopup().IsPopupVisible,"popup pick updates owner once");
            a1.ShowPopup();panel.RemoveChild(a1);
            Check(!a1.GetPopup().IsPopupVisible&&optionTree.Root.GetChildCount()==1,"removing owner closes popup");
        }
        using(var checksTree=new SceneTree(_=>null){ViewportSize=new(320,200)})
        {
            var menuOwner=new MenuButton {Size=new(100,30)};
            checksTree.Start(menuOwner);
            var popup=menuOwner.GetPopup();
            popup.HideOnCheckableItemSelection=false;
            int about=0;long activated=-1;
            popup.AboutToPopup+=()=>{about++;popup.AddCheckItem("force",19);popup.SetItemChecked(0,true);};
            popup.IdPressed+=id=>activated=id;
            menuOwner.EmitDown();menuOwner.EmitUp(true);
            Check(about==1&&popup.IsPopupVisible&&popup.IsItemChecked(0),"popup refreshes checks before opening");
            popup._GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=new(9,10)});
            popup._GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=false,Position=new(9,10)});
            Check(activated==19&&popup.IsPopupVisible,"checkable menu stays open");
            bool input=false;popup.WindowInput+=_=>{input=true;popup.SetInputAsHandled();};
            checksTree.Root.BeginInput();popup._Input(new InputEventKey{Pressed=true,Keycode=Key.Escape});
            Check(input&&popup.IsPopupVisible,"popup input callback may consume escape");
        }
        Console.WriteLine("PASS option programmatic selection, modal popup ownership, and cleanup");
        {
            var style=new StyleBoxFlat{BorderColor=Colors.Red,BgColor=Colors.Blue,ContentMarginLeft=8};
            style.SetBorderWidthAll(2);style.SetCornerRadiusAll(6);
            var cloned=(StyleBoxFlat)style.Duplicate();cloned.ContentMarginLeft=4;cloned.BorderWidthTop=0;
            Check(style.GetMargin(Side.Left)==8&&style.GetMargin(Side.Top)==2&&cloned.GetMargin(Side.Left)==4&&cloned.GetMargin(Side.Top)==0,
                "style duplicates isolate margins and border state");
            Check(style.GetPieces(new(45,24)).Any(p=>p.Border)&&style.GetPieces(new(45,24)).Any(p=>!p.Border),
                "rounded box produces border and center pieces");
            var outer=new Theme{DefaultFontSize=18};var inner=new Theme();
            outer.SetStylebox("normal","Button",style);
            outer.SetColor("font_color","Button",Colors.Green);
            inner.SetStylebox("focus","Button",new StyleBoxEmpty());
            var branch=new Control{Theme=outer};var nested=new Control{Theme=inner};var widget=new Button();
            branch.AddChild(nested);nested.AddChild(widget);
            Check(widget.GetThemeFontSize("font_size")==18&&widget.GetThemeColor("font_color")==Colors.Green&&
                widget.GetThemeStylebox("normal")==style&&widget.GetThemeStylebox("focus") is StyleBoxEmpty,"nested theme fallback");
            widget.AddThemeStyleboxOverride("normal",cloned);
            Check(widget.GetThemeStylebox("normal")==cloned,"local override wins");
            widget.RemoveThemeStyleboxOverride("normal");
            Check(widget.GetThemeStylebox("normal")==style,"removing local override restores ancestor theme");
        }
        Console.WriteLine("PASS scoped theme lookup, local precedence, and independent StyleBox duplicates");
        using(var tabsTree=new SceneTree(_=>null){ViewportSize=new(320,200)})
        {
            var tabs=new TabContainer{Size=new(180,120)};tabsTree.Start(tabs);
            var first=new Control{Name="First"};var second=new Control{Name="Second"};var third=new Control{Name="Third"};
            tabs.AddChild(first);tabs.AddChild(second);tabs.AddChild(third);
            Check(tabs.CurrentTab==0&&first.Visible&&!second.Visible&&!third.Visible,"first page owns visibility");
            var changes=new List<long>();tabs.TabChanged+=changes.Add;
            tabs.SetTabTitle(1,"Settings");tabs.CurrentTab=1;tabs.CurrentTab=1;
            Layout2D.Arrange(tabsTree.Root,new(320,200));
            Check(changes.SequenceEqual(new[]{1L})&&tabs.GetTabTitle(1)=="Settings"&&second.Visible&&!first.Visible&&
                second.Position.Y>0&&second.Size.X==180,"programmatic selection and page geometry");
            tabs.AddThemeStyleboxOverride("tab_selected",new StyleBoxFlat{BgColor=Colors.Green});
            tabs.Draw+=()=>tabs.DrawRect(new(0,0,180,30),Colors.Red);
            var tabsPaint=tabs.DrawList().ToArray();
            int script=Array.FindIndex(tabsPaint,draw=>draw.Color==Colors.Red);
            int selectedTab=Array.FindIndex(tabsPaint,draw=>draw.Color==Colors.Green);
            Check(script>=0&&selectedTab>script,"TabBar chrome layers above TabContainer script drawing");
            tabs.TabsVisible=false;Layout2D.Arrange(tabsTree.Root,new(320,200));
            Check(second.Position.Y==0&&second.Size.Y==120,"hiding headers reclaims body space");
            tabs.RemoveChild(first);
            Check(tabs.CurrentTab==0&&tabs.GetCurrentTabControl()==second&&second.Visible,"removing earlier page preserves active identity");
        }
        Console.WriteLine("PASS tab page visibility, layout, updates, and selection identity");
        {
            using var bitmap=Image.CreateEmpty(8,20,false,Image.Format.Rgba8);
            using var texture=ImageTexture.CreateFromImage(bitmap);
            var iconTabs=new TabContainer();
            iconTabs.AddChild(new Control());iconTabs.SetTabTitle(0,"");
            iconTabs.SetTabIcon(0,texture);
            Check(iconTabs.HeaderHeight>=20&&iconTabs.GetTabIcon(0)==texture,"tab icon contributes to header height");
            iconTabs.Size=new(160,60);
            Check(iconTabs.DrawList().Any(draw=>draw.Texture==texture),"TabContainer draws icon even with an empty title");

            var tabBar=new TabBar{Size=new(200,35)};
            tabBar.AddTab("",texture);tabBar.AddTab("Shop",texture);
            Check(tabBar.CurrentTab==0&&tabBar.GetTabTitle(1)=="Shop"&&tabBar.GetMinimumSize().Y>=20&&
                tabBar.DrawList().Count(draw=>draw.Texture==texture)==2,"standalone TabBar measures and draws both artwork tabs");
            var changes=new List<long>();tabBar.TabChanged+=changes.Add;
            tabBar._GuiInput(new InputEventMouseButton{Position=new(32,8),ButtonIndex=MouseButton.Left,Pressed=true});
            tabBar._GuiInput(new InputEventKey{Keycode=Key.Left,Pressed=true});
            tabBar.SetTabDisabled(1,true);
            tabBar._GuiInput(new InputEventKey{Keycode=Key.Right,Pressed=true});
            Check(tabBar.CurrentTab==0&&changes.SequenceEqual(new long[]{1,0}),"tab pointer/keyboard selection and disabled navigation");
        }
        {
            var report=new Tree{Columns=2,HideRoot=true,Size=new(140,52)};
            report.SetColumnTitleAlignment(1,HorizontalAlignment.Right);
            Check(report.GetColumnTitleAlignment(1)==HorizontalAlignment.Right,"column alignment round-trips");
            report.SetColumnCustomMinimumWidth(0,90);report.SetColumnCustomMinimumWidth(1,90);
            var root=report.CreateItem();
            var rows=Enumerable.Range(0,10).Select(_=>root.CreateChild()).ToArray();
            int[] keys=[3,1];
            rows[0].SetMeta("sort_keys",keys);
            keys[0]=9;
            var meta=rows[0].GetMeta("sort_keys");
            var copy=meta.AsInt32Array();copy[0]=4;
            Check(meta.VariantType==Variant.Type.PackedInt32Array&&meta.AsInt32Array().SequenceEqual(new[]{3,1}),
                "named packed integer metadata copies both at insertion and reading");
            rows[0].SetMeta("sort_keys",default);
            Check(!rows[0].HasMeta("sort_keys")&&rows[0].GetMeta("sort_keys",7).AsInt32()==7,"nil clears named metadata");
            rows[^1].MoveAfter(rows[0]);rows[0].MoveAfter(rows[^3]);
            Check(root.GetChild(0)==rows[^1]&&root.GetChild(8)==rows[0]&&rows[0].GetIndex()==8,"move-after handles both reorder directions");
            rows[^2].Select(1);report.EnsureCursorIsVisible();
            Check(report.GetScroll().X>0&&report.GetScroll().Y>0&&report.GetSelected()==rows[^2],"ensuring cursor visibility scrolls to the selected cell");
        }
        Console.WriteLine("PASS standalone tabs, tab icons, tree row metadata, ordering and cursor scrolling");
        {
            var mask=new Bitmap();mask.Create(new(4,2));mask.SetBit(0,0,true);mask.SetBit(3,1,true);
            var button=new TextureButton{Position=new(8,10),Size=new(40,20),TextureClickMask=mask,StretchMode=TextureButton.StretchModeEnum.Scale};
            Check(button.HasPoint(13,14)&&!button.HasPoint(23,14)&&button.HasPoint(43,25),"scaled click mask uses local texel coordinates");
            button.FlipH=true;
            Check(!button.HasPoint(13,14)&&button.HasPoint(43,14),"mirrored click mask");
            mask.SetBit(0,0,false);
            Check(!mask.GetBitv(new(0,0))&&!mask.GetBitv(new(-1,0))&&mask.GetBitv(new(3,1)),"packed mask mutation and bounds");
        }
        Console.WriteLine("PASS bitmap click mask local coordinates, scaled/flipped bounds and mutation");
        using(var modalTree=new SceneTree(_=>null))
        {
            var panel=new Control{Name="Panel"};var one=new Button{Name="One"};var two=new Button{Name="Two"};
            var helper=new Node{Name="Helper"};
            panel.AddChild(helper,@internal:Node.InternalMode.Back);panel.AddChild(one);panel.AddChild(two);
            var lifecycle=new List<string>();
            one.Ready+=()=>{Check(one.IsNodeReady(),"ready signal follows state");lifecycle.Add("ready");};
            modalTree.NodeAdded+=n=>{if(n==one){Check(!one.IsNodeReady(),"NodeAdded runs before Ready");lifecycle.Add("added");}};
            modalTree.NodeRemoved+=n=>{if(n==one)lifecycle.Add("removed");};
            modalTree.Start(panel);
            Check(panel.GetChildren().SequenceEqual(new Node[]{one,two})&&panel.Children[^1]==helper&&
                panel.GetNodeOrNull<Node>("Helper")==helper&&panel.GetNodeOrNull<Button>("Helper")==null,"internal child lookup and filtering");
            panel.MoveChild(one,-1);
            Check(one.GetIndex()==1&&panel.Children[^1]==helper&&panel.IsAncestorOf(two),"order only moves inside public children");
            panel.MouseBehaviorRecursive=Control.MouseBehaviorRecursiveEnum.Disabled;
            Check(one.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Ignore,"disabled pointer branch inherits");
            one.MouseBehaviorRecursive=Control.MouseBehaviorRecursiveEnum.Enabled;
            Check(one.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Stop,"enabled nested pointer branch overrides");
            var visibility=new List<bool>();
            one.VisibilityChanged+=()=>visibility.Add(one.IsVisibleInTree());
            panel.Hide();panel.Show();
            Check(visibility.SequenceEqual(new[]{false,true}),"visibility propagates to shown children");
            panel.RemoveChild(one);panel.AddChild(one);
            Check(one.IsNodeReady()&&lifecycle.SequenceEqual(new[]{"added","ready","removed","added"}),"reattach does not repeat Ready");
        }
        Console.WriteLine("PASS internal children, order, node lifecycle, nested pointer policy and visibility propagation");
        {
            var image=new Texture2D("progress-test",120,24);
            var bar=new TextureProgressBar{TextureProgress=image,Value=50};
            Check(bar.DrawList().Single().Rect.Size==new Vector2(60,24),"initial texture progress clipping");
            bar.MaxValue=200;
            Check(bar.DrawList().Single().Rect.Size==new Vector2(30,24),"range change redraws unchanged value");
            bar.FillMode=(int)TextureProgressBar.FillModeEnum.RightToLeft;
            bar.TextureProgressOffset=new(3,4);
            var piece=bar.DrawList().Single();
            Check(piece.Source?.Position==new Vector2(90,0)&&piece.Rect.Position==new Vector2(93,4),"direction and offset use original texels");
            bar.SetValueNoSignal(0);Check(bar.DrawList().Count==0,"silent zero value clears fill");
        }
        Console.WriteLine("PASS texture progress crop, bounds change, offset and silent clearing");
        {
            var texture=new Texture2D("radial-progress",80,48);
            var bar=new TextureProgressBar
            {
                TextureUnder=texture,TextureProgress=texture,TextureOver=texture,
                FillMode=(int)TextureProgressBar.FillModeEnum.Clockwise,Value=25,
                RadialInitialAngle=360,TextureProgressOffset=new(3,2)
            };
            var commands=bar.DrawList();
            var mask=commands[1].TextureMask!;
            Check(commands.Count==3&&commands[0].TextureMask==null&&commands[2].TextureMask==null&&
                commands[1].Rect==new Rect2(3,2,80,48),"radial progress clips only its middle texture");
            Check(mask.Length==4&&mask[0]==new Vector2(.5f,.5f)&&
                mask[1].DistanceSquaredTo(new(.5f,0))<1e-8f&&
                mask[2].DistanceSquaredTo(new(1,0))<1e-8f&&
                mask[3].DistanceSquaredTo(new(1,.5f))<1e-8f,"clockwise quarter fan");
            bar.RadialInitialAngle=-30;
            bar.RadialCenterOffset=new(200,-100);
            Check(bar.RadialInitialAngle==330&&bar.DrawList()[1].TextureMask![0]==new Vector2(1,0),
                "angle wraps and center clips to the texture boundary");
            bar.RadialFillDegrees=500;bar.Value=100;
            Check(bar.RadialFillDegrees==360&&bar.DrawList()[1].TextureMask is null,"full turn becomes the whole texture");
            bar.RadialFillDegrees=-1;
            Check(bar.RadialFillDegrees==0&&bar.DrawList().Count==2,"zero angle leaves background and overlay");
        }
        Console.WriteLine("PASS radial texture progress fan, properties, layer order, full and empty fills");
        {
            var button=new Button{ToggleMode=true};
            button.NotifyMouseOver(true);
            Check(button.GetDrawMode()==BaseButton.DrawMode.Hover,"hovered toggle before pressing");
            button.EmitDown(pointer:true);
            Check(button.GetDrawMode()==BaseButton.DrawMode.Pressed,"pointer down previews press");
            button.NotifyMouseOver(false);
            Check(button.GetDrawMode()==BaseButton.DrawMode.Normal,"drag outside cancels preview");
            button.KeepPressedOutside=true;
            Check(button.GetDrawMode()==BaseButton.DrawMode.Pressed,"explicit keep-outside retains preview");
            button.NotifyMouseOver(true);button.EmitUp(true);
            Check(button.GetDrawMode()==BaseButton.DrawMode.HoverPressed,"toggle stays pressed when released over it");
            button.EmitDown(pointer:true);
            Check(button.GetDrawMode()==BaseButton.DrawMode.Normal,"pressed toggle previews unpress");
            button.EmitUp(true);
            button.Disabled=true;
            Check(button.GetDrawMode()==BaseButton.DrawMode.Disabled,"disabled overrides hover state");
        }
        Console.WriteLine("PASS pointer capture preview, toggle, drag-out and disabled draw modes");
    }

    private static void AutosizedRichText()
    {
        using var tree=new SceneTree(_=>null){ViewportSize=new(320,200)};
        var font=new FontFile("fit",size=>(size*.75f,size*.25f),(line,size,_)=>line.Length*size*.5f);
        tree.BindProjectFont(font,font);
        var rich=new RichTextLabel
        {
            Size=new(120,42),AutowrapMode=TextServer.AutowrapMode.Off,ScrollActive=false,
            BbcodeEnabled=true,ResizeFontToFit=true,Text="[font_size=32]H[/font_size] H"
        };
        tree.Start(rich);
        Check(rich.GetRenderedFontSize()==21&&rich.GetMinimumSize()==new Vector2(0,10),"rich font fit and minimum size");
        Check(rich.DrawList().Where(d=>d.Text is not null).Select(d=>d.Text!.Size).SequenceEqual([42,21]),"only chosen rich sizes reach drawing");
        rich.Size=new(120,64);
        Check(rich.GetRenderedFontSize()==32,"height changes invalidate an unwrapped document");
        rich.AddThemeFontSizeOverride("normal_font_size",32);
        Check(rich.GetRenderedFontSize()==60,"theme font size changes recompute the BBCode ratio");
        rich.MinimumFontSize=22;rich.MaximumFontSize=12;
        Check(rich.GetRenderedFontSize()==22,"rich minimum wins when bounds cross");
        rich.ResizeFontToFit=false;
        Check(rich.GetRenderedFontSize()==32,"disabling rich fit restores the theme size");
        Console.WriteLine("PASS rich font fit, relative spans, resize and theme invalidation");
    }

    private static void RichTextAndAdvancedWidgets(ActionState state)
    {
        using(var richTree=new SceneTree(_=>null))
        {
            var font=new FontFile("font",sz=>(sz*.75f,sz*.25f),(line,sz,width)=>line.Length*sz*.5f);
            richTree.BindProjectFont(font,font);
            var rich=new RichTextLabel {BbcodeEnabled=true,FitContent=true,AutowrapMode=TextServer.AutowrapMode.Off};
            richTree.Start(rich);
            using var image=Image.CreateEmpty(8,12,false,Image.Format.Rgba8);
            using var icon=ImageTexture.CreateFromImage(image);
            icon.TakeOverPath("res://icon.tres");
            rich.Text="[color=#123456]AB[/color][img width=10 height=12]res://icon.tres[/img]\n[lb]C[rb]";
            Check(rich.GetParsedText()=="AB \n[C]"&&rich.GetTotalCharacterCount()==7&&rich.GetLineCount()==2,"BBCode characters and image slot");
            Check(rich.GetContentWidth()==26&&rich.DrawList().Any(r=>r.Texture==icon),"exact layout width and inline image record");
            rich.VisibleCharacters=1;
            Check(rich.DrawList().Single().Text?.Line=="A","scalar character reveal");
            icon.TakeOverPath("res://renamed.tres");
            Check(GD.Load<Texture2D>("res://icon.tres")==null&&GD.Load<Texture2D>("res://renamed.tres")==icon,"managed texture alias moves");
            icon.Dispose();
            Check(GD.Load<Texture2D>("res://renamed.tres")==null,"disposed texture alias invalidated");
            rich.VisibleCharacters=-1;
            rich.Text="甲乙丙丁";rich.Size=new(16,100);rich.AutowrapMode=TextServer.AutowrapMode.WordSmart;
            Check(rich.GetLineCount()==2&&rich.GetLineRange(0)==new Vector2I(0,1)&&rich.GetLineRange(1)==new Vector2I(2,4),"wrapped CJK line ranges");
            rich.SelectionEnabled=true;
            rich._GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=new(0,0)});
            rich._GuiInput(new InputEventMouseMotion{ButtonMask=MouseButtonMask.Left,Position=new(8,18)});
            rich._GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=new(8,18)});
            Check(rich.GetSelectedText()=="甲乙丙","wrapped selection spans CJK lines");
            rich._GuiInput(new InputEventKey{Keycode=Key.C,Pressed=true,CtrlPressed=true});
            Check(DisplayServer.ClipboardGet()=="甲乙丙","copy selected CJK");
            rich.Text="new text";Check(rich.GetSelectedText()=="","changing content invalidates selection");
        }
        Console.WriteLine("PASS styled runs, inline images, reveal, resource alias lifetime and wrapped ranges");
        using(var progressTree=new SceneTree(_=>null){ViewportSize=new(320,200)})
        {
            var strip=new ProgressBar{Size=new(180,16),Indeterminate=true};
            progressTree.Start(strip);
            var frame=new FrameLoop(60);
            frame.Tick(progressTree.Root,state,.2);
            Check(strip.IndeterminateFill()==new Rect2(8,0,32,16),"progress motion and bounded width");
            strip.Visible=false;
            frame.Tick(progressTree.Root,state,.1);
            Check(strip.IndeterminateFill()==new Rect2(8,0,32,16),"hidden progress does not animate");
            strip.Indeterminate=false;strip.Indeterminate=true;
            Check(!strip.IndeterminateFill().HasArea(),"new indeterminate cycle starts empty");
        }
        Console.WriteLine("PASS indeterminate strip motion, hidden state and reset");
        using(var splitTree=new SceneTree(_=>null){ViewportSize=new(320,200)})
        {
            var split=new HSplitContainer{Size=new(300,150),SplitOffsets=[220]};
            var left=new Control{CustomMinimumSize=new(210,0)};
            var right=new Control{CustomMinimumSize=new(40,10),SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};
            split.AddChild(left);split.AddChild(right);splitTree.Start(split);
            Layout2D.Arrange(splitTree.Root,splitTree.ViewportSize);
            Check(left.Size.X==220&&right.Position.X==232&&split._HasPoint(new(221,5))&&!split._HasPoint(new(100,5)),"two-pane split and grip hit area");
            split.SetSplitOffset(0,500);Layout2D.Arrange(splitTree.Root,splitTree.ViewportSize);
            Check(right.Size.X==40&&right.Position.X==260,"right pane minimum clamps divider");
            right.Hide();Layout2D.Arrange(splitTree.Root,splitTree.ViewportSize);
            Check(left.Size.X==300&&!split._HasPoint(new(221,5)),"a single visible pane fills the split");
        }
        Console.WriteLine("PASS split pane minimums, explicit offset and single-pane layout");
        using(var editTree=new SceneTree(_=>null))
        {
            var edit=new TextEdit{Size=new(180,100)};
            editTree.Start(edit);
            int changed=0,set=0;edit.TextChanged+=()=>changed++;edit.TextSet+=()=>set++;
            edit.Text="甲\r\nÅ😀";
            Check(edit.GetLineCount()==2&&edit.GetLine(1)=="Å😀"&&set==1&&changed==0,"silent programmatic multiline set");
            edit.SetCaretLine(1);edit.SetCaretColumn(3);
            edit.EditKey(new InputEventKey{Keycode=Key.Backspace,Pressed=true});
            edit.EditKey(new InputEventKey{Keycode=Key.Backspace,Pressed=true});
            Check(edit.Text=="甲\n"&&edit.GetCaretColumn()==0&&changed==0,"grapheme deletions and deferred signal");
            editTree.Flush();Check(changed==1,"text changed batches within one frame");
            edit.Select(0,0,1,0);
            edit.EditKey(new InputEventKey{Keycode=Key.C,CtrlPressed=true,Pressed=true});
            Check(DisplayServer.ClipboardGet()=="甲\n","multiline selection copies full contents");
            DisplayServer.ClipboardSet("開戰\n城池");
            edit.EditKey(new InputEventKey{Keycode=Key.V,CtrlPressed=true,Pressed=true});
            Check(edit.Text=="開戰\n城池"&&edit.GetCaretLine()==1&&edit.GetCaretColumn()==2,"clipboard replaces cross-line selection");
            edit.Undo();Check(edit.Text=="甲\n"&&edit.HasSelection(),"undo restores text and caret selection");
            edit.Redo();Check(edit.Text=="開戰\n城池","redo reapplies clipboard edit");
            edit.Editable=false;edit.CommitText("X");Check(edit.Text=="開戰\n城池","read-only text ignores commits");
        }
        Console.WriteLine("PASS multiline graphemes, edit coalescing, clipboard, selection and undo/redo");
        using(var rosterTree=new SceneTree(_=>null){ViewportSize=new(320,200)})
        {
            var tree=new Tree{Columns=3,HideRoot=true,ColumnTitlesVisible=true,Size=new(210,82),SelectMode=Tree.SelectModeEnum.Row};
            rosterTree.Start(tree);var rootItem=tree.CreateItem();var group=tree.CreateItem(rootItem);group.SetText(0,"軍團");
            var leaf=tree.CreateItem(group);leaf.SetText(0,"武將");leaf.SetMetadata(0,123);leaf.SetTooltipText(0,"武將 [123]");
            var next=tree.CreateItem(rootItem);next.SetText(0,"其他");
            int rows=0;tree.ItemSelected+=()=>rows++;
            leaf.Select(0);leaf.Select(1);
            Check(tree.GetSelected()==leaf&&leaf.IsSelected(1)&&rows==1&&leaf.GetParent()==group&&leaf.GetMetadata(0).AsInt32()==123,"row and identity");
            Check(tree.GetItemAreaRect(leaf).HasArea(),"open branch has layout");
            group.Collapsed=true;Check(!tree.GetItemAreaRect(leaf).HasArea(),"collapsed branch has no layout or pick area");
            group.Visible=false;Check(!tree.GetItemAreaRect(group).HasArea()&&tree.GetItemAreaRect(next).HasArea(),"filter visibility moves rows");
            tree.SelectMode=Tree.SelectModeEnum.Single;leaf.SetSelectable(0,false);int cells=0;tree.CellSelected+=()=>cells++;
            leaf.Select(0);leaf.Select(2);Check(tree.GetSelectedColumn()==2&&cells==1,"cell activation skips disabled cell");
            tree.Clear();Check(!GodotObject.IsInstanceValid(leaf)&&tree.GetRoot()==null&&tree.GetSelected()==null,"clear invalidates item handles");
        }
        Console.WriteLine("PASS tree metadata, row and cell selection, collapse, filter and clear");
        using(var scene=new SceneTree(_=>null))
        {
            var tree=new Tree{Columns=2,HideRoot=true,HideFolding=true,ColumnTitlesVisible=true,AllowRmbSelect=true,Size=new(180,160)};
            tree.AddThemeConstantOverride("h_separation",3);
            tree.AddThemeConstantOverride("v_separation",1);
            scene.Start(tree);
            var root=tree.CreateItem();
            var tall=root.CreateChild();tall.CustomMinimumHeight=45;
            var shortRow=root.CreateChild();
            var area=tree.GetItemAreaRect(tall,0);
            var next=tree.GetItemAreaRect(shortRow,0);
            Check(area.Size.Y==47&&next.Position.Y==area.End.Y&&tall.GetTree()==tree&&shortRow.GetIndex()==1,
                "custom tree row height, geometry and child index");
            Check(tree.GetItemAtPosition(new(3,area.End.Y-1))==tall&&tree.GetItemAtPosition(new(3,area.End.Y))==shortRow,
                "tree hit test honors variable row boundaries");
            int clicks=0,draws=0;
            tree.ColumnTitleClicked+=(column,button)=>{if(column==1&&button==(long)MouseButton.Left)clicks++;};
            var headerPoint=new Vector2(tree.GetColumnWidth(0)+3,3);
            tree.AddThemeStyleboxOverride("title_button_hover",new StyleBoxFlat{BgColor=Colors.Blue});
            tree.AddThemeStyleboxOverride("title_button_pressed",new StyleBoxFlat{BgColor=Colors.Green});
            tree._GuiInput(new InputEventMouseMotion{Position=headerPoint});
            Check(tree.DrawList().Any(draw=>draw.Color==Colors.Blue),"Tree header applies hover style");
            tree._GuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=headerPoint});
            Check(clicks==0&&tree.DrawList().Any(draw=>draw.Color==Colors.Green),"Tree header shows pressed style before release");
            tree._GuiInput(new InputEventMouseButton{Pressed=false,ButtonIndex=MouseButton.Left,Position=headerPoint});
            Check(clicks==1&&tree.DrawList().Any(draw=>draw.Color==Colors.Blue),"Tree title signal and released style");
            tree._GuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Right,Position=new(3,next.Position.Y+1)});
            tall.SetCustomBgColor(0,Colors.White);
            tall.SetCellMode(0,TreeItem.TreeCellMode.Custom);
            tall.SetCustomDrawCallback(0,Callable.From<TreeItem,Rect2>((item,rect)=>
            {
                if(item==tall&&rect==new Rect2(area.Position+new Vector2(3,0),area.Size-new Vector2(3,0)))draws++;
                tree.DrawRect(rect,new Color(1,0,0));
            }));
            Check(tree.DrawList().Count>0&&draws==1&&clicks==1&&tree.GetSelected()==shortRow,
                "tree header, right selection and custom draw receive live events");
            shortRow.MoveBefore(tall);
            Check(shortRow.GetIndex()==0&&tall.GetIndex()==1&&tree.GetItemAtPosition(new(2,area.Position.Y+1))==shortRow,
                "reordering updates row indices and hit test");

        }
        Console.WriteLine("PASS tree variable row boundaries, header, right selection and custom painting");
        TreePaintingParity();
        TreeColumnWidths();
        TreeLayoutCache();
        using(var dragTree=new SceneTree(_=>null))
        {
            var probe=new DragSourceProbe();dragTree.Start(probe);
            Check(!dragTree.Root.BeginGuiDrag(probe,new(2,3),out var preview)&&preview==null&&probe.Preview!.IsFreed,"rejected payload disposes pending preview");
            probe.Offer=true;
            Check(dragTree.Root.BeginGuiDrag(probe,new(2,3),out preview)&&preview==probe.Preview&&!preview!.IsInsideTree(),"accepted payload transfers preview ownership");
            var data=dragTree.Root.GuiGetDragData().AsGodotDictionary();
            Check(data["source"].AsGodotObject()==probe&&data["id"].AsInt32()==120&&dragTree.Root.GuiIsDragging(),"typed local drag payload");
            preview!.Free();dragTree.Root.EndGuiDrag();Check(!dragTree.Root.GuiIsDragging(),"drag end clears viewport payload");
            var stroke=probe.DrawList().Single();
            Check(stroke.Rect.Size==new Vector2(5,2)&&stroke.LocalTransform is {} transform&&transform*new Vector2(5,0)==new Vector2(5,7),"oriented line records exact geometry");
        }
        Console.WriteLine("PASS drag payload lifecycle and oriented insertion stroke geometry");
    }

    private static void TreePaintingParity()
    {
        using var scene=new SceneTree(_=>null);
        var font=new FontFile("tree metrics",s=>(s*.75f,s*.25f),(text,s,_)=>text.Length*s*.4f);
        var header=new StyleBoxFlat{BgColor=new(1,1,1,.18f),ContentMarginLeft=2,ContentMarginRight=6};
        var tree=new Tree{Columns=3,HideRoot=true,ColumnTitlesVisible=true,Size=new(135,135),
            Theme=new Theme{DefaultFont=font,DefaultFontSize=18}};
        tree.AddThemeStyleboxOverride("panel",new StyleBoxEmpty());
        tree.AddThemeStyleboxOverride("title_button_normal",header);
        tree.AddThemeConstantOverride("v_separation",1);
        tree.AddThemeConstantOverride("item_margin",3);
        for(int i=0;i<tree.Columns;i++)tree.SetColumnCustomMinimumWidth(i,45);
        tree.SetColumnTitle(0,"Slot");
        tree.SetColumnTitle(1,"I");
        scene.Start(tree);
        var root=tree.CreateItem();
        var section=root.CreateChild();
        section.SetText(0,"Auto saves");section.SetExpandRight(0,true);
        section.SetTextAlignment(0,HorizontalAlignment.Center);
        section.SetCustomBgColor(0,Colors.White);
        section.SetCustomBgColor(1,Colors.Red);
        section.SetCellMode(2,TreeItem.TreeCellMode.Custom); // A real cell stops the span.
        int drawn=0;
        section.SetCustomDrawCallback(2,Callable.From<TreeItem,Rect2>((_,_)=>drawn++));
        var slot=root.CreateChild();slot.SetText(0,"No. 0");
        var tall=root.CreateChild();tall.CustomMinimumHeight=48;
        Check(tree.GetItemAreaRect(slot).Size.Y==20&&tree.GetItemAreaRect(tall).Size.Y==50,
            "Tree row spacing applies to normal and custom minima");
        var marker=new Color(.1f,.2f,.3f);
        tree.Draw+=()=>
        {
            tree.DrawSetTransform(new(2,3));
            tree.DrawRect(new(0,0,1,18),marker);
        };
        var paint=tree.DrawList().ToArray();
        var heading=paint.Single(d=>d.Text?.Line=="Slot").Text!;
        var fractionalHeading=paint.Single(d=>d.Text?.Line=="I").Text!;
        var caption=paint.Single(d=>d.Text?.Line=="Auto saves").Text!;
        var number=paint.Single(d=>d.Text?.Line=="No. 0").Text!;
        Check(heading.Baseline.X==8&&heading.Width==37&&heading.PreserveSubpixelX&&fractionalHeading.Baseline.X==63.5f&&
            !caption.PreserveSubpixelX&&!paint.Any(d=>d.Color==new Color(.17f,.20f,.24f)),
            "themed Tree header does not fill with default dark background");
        int foreground=Array.FindIndex(paint,d=>d.Text==heading);
        int ownDraw=Array.FindIndex(paint,d=>d.Color==marker);
        int rowDraw=Array.FindIndex(paint,d=>d.Text==caption);
        Check(rowDraw>=0&&rowDraw<ownDraw&&ownDraw<foreground&&paint[foreground].LocalTransform is null&&
            tree.DrawClips!.Last().Start>ownDraw,
            "Tree header is a clean, clipped overlay above script drawing");
        Check(caption.Width==87&&drawn==1&&
            paint.Any(d=>d.Text is null&&d.Color==Colors.White&&d.Rect==new Rect2(0,18,90,20))&&
            !paint.Any(d=>d.Color==Colors.Red),
            "Tree spans paint one background, stop at a real cell and show centered text");
        Check(number.Baseline.X==3&&number.Width==42,"themed Tree indentation leaves room for a narrow column");
        Console.WriteLine("PASS Tree themed header, spans, cell margins and row spacing");
    }

    private static void TreeColumnWidths()
    {
        using var scene=new SceneTree(_=>null);
        var font=new FontFile("column metrics",s=>(s,0),(text,s,_)=>text.Length*s);
        var tree=new Tree{Columns=3,HideRoot=true,ColumnTitlesVisible=true,ScrollHorizontalEnabled=false,
            Size=new(362,150),Theme=new Theme{DefaultFont=font,DefaultFontSize=12}};
        var header=new StyleBoxEmpty();
        header.SetContentMargin(Side.Left,2);
        header.SetContentMargin(Side.Right,2);
        tree.AddThemeStyleboxOverride("title_button_normal",header);
        tree.AddThemeConstantOverride("item_margin",3);
        tree.AddThemeConstantOverride("h_separation",3);
        tree.SetColumnTitle(0,"First");tree.SetColumnTitle(1,"Two");tree.SetColumnTitle(2,"End");
        tree.SetColumnExpandRatio(0,4);tree.SetColumnExpandRatio(1,2);tree.SetColumnExpandRatio(2,2);
        scene.Start(tree);
        var row=tree.CreateItem().CreateChild();
        row.SetText(0,"Long caption");
        Check(Widths(173,94,94)&&tree.GetItemAreaRect(row,1).Position.X==173,
            "Tree measures headers before allocating whole-pixel shares");
        row.SetTextOverrunBehavior(0,TextServer.OverrunBehavior.NoTrimming);
        Check(Widths(214,73,73),"untrimmed text participates in Tree minimum width");
        row.Visible=false;Check(Widths(173,94,94),"hidden row no longer contributes to Tree column width");
        row.Visible=true;tree.SetColumnClipContent(0,true);
        Check(Widths(173,94,94),"clipping content preserves the heading minimum");
        tree.SetColumnClipContent(0,false);row.SetText(0,"Short");
        Check(Widths(173,94,94),"changing cell text invalidates Tree column measurement");
        tree.SetColumnTitle(1,"Second");
        Check(Widths(155,121,85),"changing a heading rebalances expandable columns");
        tree.SetColumnExpand(0,false);tree.SetColumnExpand(1,false);tree.SetColumnExpand(2,false);
        Check(Widths(64,76,40),"fixed Tree columns do not absorb unused space");
        tree.SetColumnCustomMinimumWidth(0,82);
        Check(Widths(82,76,40),"custom column minimum survives automatic measurement");
        Console.WriteLine("PASS Tree measured columns, weighted pixel shares, clipping and invalidation");

        bool Widths(int left,int middle,int right)=>
            tree.GetColumnWidth(0)==left&&tree.GetColumnWidth(1)==middle&&tree.GetColumnWidth(2)==right;
    }

    private static void TreeLayoutCache()
    {
        using var scene=new SceneTree(_=>null);
        var tree=new Tree{Columns=2,HideRoot=true,ColumnTitlesVisible=true,Size=new(180,90)};
        scene.Start(tree);
        var root=tree.CreateItem();
        var first=root.CreateChild();var second=root.CreateChild();
        first.CustomMinimumHeight=45;
        second.CustomMinimumHeight=70;
        for(int i=2;i<10_000;i++)root.CreateChild();
        var area=tree.GetItemAreaRect(first);
        Vector2 point=new(3,area.Position.Y+.5f);
        for(int i=0;i<128;i++)Check(tree.GetItemAtPosition(point)==first,"warm tree hit");
        long allocated=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<1024;i++)Check(tree.GetItemAtPosition(point)==first,"cached tree hit");
        Check(GC.GetAllocatedBytesForCurrentThread()==allocated,"warmed tree hits are allocation-free for 10,000 rows");

        first.CustomMinimumHeight=50;
        Check(tree.GetItemAreaRect(second).Position.Y==area.Position.Y+58,"cache invalidates on item height");
        first.Visible=false;Check(tree.GetItemAtPosition(point)==second,"cache invalidates on visibility");
        first.Visible=true;
        second.MoveBefore(first);Check(tree.GetItemAtPosition(point)==second,"cache invalidates on reordering");
        tree.AddThemeFontSizeOverride("title_button_font_size",28);
        Check(tree.GetItemAreaRect(second).Position.Y>area.Position.Y,"cache invalidates on theme");
        int wide=tree.GetColumnWidth(0);
        tree.Size=new(140,90);Check(tree.GetColumnWidth(0)<wide,"cache invalidates on resize");
        tree.SetColumnCustomMinimumWidth(0,170);Check(tree.GetColumnWidth(0)==170,"cache invalidates on column width");
        tree.SetColumnExpandRatio(1,3);tree.SetColumnCustomMinimumWidth(0,24);
        Check(tree.GetColumnWidth(1)>tree.GetColumnWidth(0),"cache invalidates on column ratio");
        tree.ScrollToItem(first,true);Check(tree.GetScroll().Y>0,"scroll sets a nonzero cached offset");
        tree.Clear();Check(tree.GetScroll()==Vector2.Zero&&tree.GetItemAtPosition(point)==null,"cache resets on clear");
        Console.WriteLine("PASS Tree layout invalidations and allocation-free hits for 10,000 rows");
    }

    private static void DialogModality()
    {
        GuiFocusReentrancy();
        using(var dialogTree=new SceneTree(_=>null){ViewportSize=new(640,360)})
        {
            var owner=new Control();
            var back=new Button {FocusMode=Control.FocusModeEnum.All};
            owner.AddChild(back);dialogTree.Start(owner);
            var dialog=new ConfirmationDialog {DialogHideOnOk=false,DialogText="Confirm"};
            owner.AddChild(dialog);
            var popup=new PopupPanel();
            var inner=new Button {FocusMode=Control.FocusModeEnum.All};
            popup.AddChild(inner);owner.AddChild(popup);
            dialog.GetOkButton().FocusMode=Control.FocusModeEnum.All;
            var focus=new UiFocus([back,dialog.GetOkButton(),inner]);
            focus.Attach();dialogTree.Root.FocusOwner=()=>focus.Focused;
            back.GrabFocus();
            Check(!dialog.Visible&&!dialog.GetOkButton().IsVisibleInTree(),"unshown dialog controls hidden");
            int confirmed=0,canceled=0;dialog.Confirmed+=()=>confirmed++;dialog.Canceled+=()=>canceled++;
            dialog.PopupCentered(new(240,140));
            Check(dialog.Visible&&dialog.GetOkButton().IsVisibleInTree()&&!dialogTree.AllowsModalInput(back)&&focus.Focused==dialog.GetOkButton(),
                "embedded modal isolates background and moves focus");
            dialog.GetOkButton().Press();
            Check(confirmed==1&&dialog.Visible,"hold modal on confirm");
            dialog.GetCancelButton().Press();dialogTree.Flush();
            Check(canceled==1&&!dialog.Visible&&dialogTree.AllowsModalInput(back)&&focus.Focused==back,
                "cancel hides and restores modal domain and focus");

            popup.Popup(new(new(20,20),new(200,100)));
            inner.GrabFocus();
            Check(focus.Focused==inner&&inner.IsVisibleInTree(),"popup descendant can take focus while shown");
            dialogTree.NotifyApplicationFocus(false);
            Check(!popup.Visible&&focus.Focused==back&&!inner.IsVisibleInTree(),
                "deactivating the app closes the popup panel and restores the previous focus");
            popup.Popup(new(new(20,20),new(200,100)));
            inner.GrabFocus();
            owner.RemoveChild(popup);
            Check(focus.Focused is null,"exiting a popup clears its focus without restoring storage from the prior open");
            popup.Free();
        }
        using(var tree=new SceneTree(_=>null){ViewportSize=new(640,360)})
        {
            var owner=new Control();
            tree.Start(owner);
            var modal=new Window{ForceNative=true};
            var modalButton=new Button();
            modal.AddChild(modalButton);owner.AddChild(modal);
            var dialog=new AcceptDialog();
            owner.AddChild(dialog);dialog.Show();
            Check(tree.AllowsModalInput(dialog.GetOkButton()),"embedded dialog takes input on the owner surface");
            tree.SetNativeModal(tree.Root,modal);
            Check(!tree.AllowsModalInput(dialog.GetOkButton())&&tree.AllowsModalInput(modalButton),
                "an embedded dialog cannot bypass the owner block or stop the native modal receiving input");
            var panel=new PopupPanel();var panelButton=new Button();
            panel.AddChild(panelButton);owner.AddChild(panel);panel.Popup(new(new(20,20),new(200,100)));
            Check(!tree.AllowsModalInput(panelButton)&&tree.AllowsModalInput(modalButton),
                "an embedded popup is also local to the blocked owner surface");
            tree.SetNativeModal(tree.Root,null);
            Check(tree.AllowsModalInput(panelButton),"closing the native modal restores embedded popup input");
            panel.Hide();
            var childDialog=new AcceptDialog();
            modal.AddChild(childDialog);childDialog.Show();
            int canceled=0;dialog.Canceled+=()=>canceled++;
            dialog._Input(new InputEventKey {Keycode=Key.Escape,Pressed=true});
            Check(canceled==1&&childDialog.Visible,
                "a newer dialog on another surface cannot intercept this surface's modal cancel");
        }
        Console.WriteLine("PASS dialog visibility, modality, hide-on-ok and popup focus restoration");
    }

    private static void GuiFocusReentrancy()
    {
        using var scene=new SceneTree(_=>null);
        var root=new Control();
        var a=new Button {Name="A"};
        var c=new Button {Name="C"};
        var d=new Button {Name="D"};
        root.AddChild(a);root.AddChild(c);root.AddChild(d);
        scene.Start(root);
        var focus=new UiFocus([a,c,d]);focus.Attach();
        scene.Root.FocusOwner=()=>focus.Focused;
        var events=new List<string>();
        scene.Root.GuiFocusChanged+=owner=>events.Add("changed:"+owner.Name);
        a.FocusExited+=()=>
        {
            Check(scene.Root.GuiGetFocusOwner() is null&&!a.HasFocus(),"old focus clears before exit signal");
            events.Add("exit:A");d.GrabFocus(hideFocus:true);
        };
        d.FocusEntered+=()=>
        {
            Check(d.HasFocus()&&!d.HasVisibleFocus(),"nested focus owns its notification and visibility");
            events.Add("enter:D");
        };
        c.FocusEntered+=()=>
        {
            Check(c.HasFocus()&&c.HasVisibleFocus()&&scene.Root.GuiGetFocusOwner()==c,
                "outer requested focus owns its enter notification");
            events.Add("enter:C");
        };
        a.GrabFocus();
        events.Clear();
        c.GrabFocus();
        Check(focus.Focused==c&&events.SequenceEqual(["exit:A","changed:D","enter:D","changed:C","enter:C"]),
            "Godot focus signal order across a reentrant grab");

        a.GrabFocus();
        a.FocusExited+=()=>root.RemoveChild(c);
        events.Clear();
        c.GrabFocus();
        Check(focus.Focused==d&&c.GetTree() is null&&events.SequenceEqual(["exit:A","changed:D","enter:D"]),
            "removing the requested focus in the exit callback skips its enter signal");
        c.Free();
        Console.WriteLine("PASS reentrant GUI focus signals see the correct owner and skip a removed target");
    }

}
