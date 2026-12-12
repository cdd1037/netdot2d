using Godot;

internal static partial class UnitChecks
{
    private sealed class PatternStyle(CanvasItem owner,Color line,RenderingServer.CanvasItemTextureRepeat repeat):StyleBox
    {
        private static readonly Texture2D Pattern=new("pattern",8,8);
        public Rid LastHandle;
        public override void _Draw(Rid canvas,Rect2 rect)
        {
            Check(GetCurrentItemDrawn()==owner&&canvas.IsValid,"StyleBox sees the current canvas");
            LastHandle=canvas;
            RenderingServer.CanvasItemSetDefaultTextureRepeat(canvas,repeat);
            Pattern.DrawRectRegion(canvas,rect,new Rect2(rect.Position+new Vector2(7,9),rect.Size),clipUv:false);
            RenderingServer.CanvasItemAddRect(canvas,new(rect.Position,new Vector2(1,rect.Size.Y)),line);
        }
    }

    private static void CustomStylesAndUiQueries()
    {
        using var scene=new SceneTree(_=>null){ViewportSize=new(300,200)};
        var panel=new Control();
        var list=new Tree{Columns=2,HideRoot=true,Size=new(100,90),SelectMode=Tree.SelectModeEnum.Row};
        panel.AddChild(list);scene.Start(panel);
        var bg=new PatternStyle(list,Colors.White,RenderingServer.CanvasItemTextureRepeat.Enabled);
        var selected=new PatternStyle(list,Colors.Blue,RenderingServer.CanvasItemTextureRepeat.Disabled);
        var hovered=new PatternStyle(list,Colors.Red,RenderingServer.CanvasItemTextureRepeat.Mirror);
        var theme=new Theme();
        theme.SetStylebox("panel","Tree",bg);panel.Theme=theme;
        Check(list.HasThemeStylebox("panel")&&!list.HasThemeStyleboxOverride("panel"),"inherited style is not a local override");
        list.AddThemeColorOverride("font_color",Colors.Black);
        list.AddThemeConstantOverride("probe",0);
        list.AddThemeStyleboxOverride("selected",selected);
        list.AddThemeStyleboxOverride("hovered_selected",hovered);
        Check(list.HasThemeColorOverride("font_color")&&list.HasThemeConstant("probe")&&list.HasThemeStyleboxOverride("selected")&&
            !list.HasThemeColorOverride("missing")&&!list.HasThemeFont("missing")&&!list.HasThemeFontSize("missing"),
            "theme queries distinguish missing items from their defaults");
        list.RemoveThemeColorOverride("font_color");
        Check(!list.HasThemeColorOverride("font_color"),"override queries reflect changes");

        var root=list.CreateItem();var first=root.CreateChild();var second=root.CreateChild();
        Check(first.GetPrev() is null&&first.GetNext()==second&&second.GetPrev()==first&&second.GetNext() is null,"row sibling navigation");
        first.Select(0);
        var draw=list.DrawList();
        Check(draw.Count(d=>d.Texture is not null)==2&&
            draw.Any(d=>d.RepeatOverride==CanvasItem.TextureRepeatEnum.Enabled)&&
            draw.Any(d=>d.RepeatOverride==CanvasItem.TextureRepeatEnum.Disabled&&d.Rect.Size.X==100)&&
            draw.Any(d=>d.Color==Colors.Blue)&&!bg.LastHandle.IsValid&&bg.GetCurrentItemDrawn() is null,
            "one custom selection per row, scoped texture repeat and rectangle commands");
        list._GuiInput(new InputEventMouseMotion{Position=new(5,5)});
        draw=list.DrawList();
        Check(draw.Any(d=>d.RepeatOverride==CanvasItem.TextureRepeatEnum.Mirror)&&draw.Any(d=>d.Color==Colors.Red),
            "hovered rows use the hovered selection style and mirrored repeat");
        list._GuiInput(new InputEventMouseMotion{Position=new(5,70)});
        Check(list.DrawList().All(d=>d.Color!=Colors.Red),"moving off the selected row restores its normal style");

        var canvas=new Control();
        var ordinary=new PatternStyle(canvas,Colors.White,RenderingServer.CanvasItemTextureRepeat.Enabled);
        canvas.Draw+=()=>
        {
            Check(ordinary.GetCurrentItemDrawn()==canvas,"draw context is also visible in the canvas callback");
            ordinary.Draw(canvas.GetCanvasItem(),new(0,0,10,10));
            RenderingServer.CanvasItemSetDefaultTextureRepeat(canvas.GetCanvasItem(),RenderingServer.CanvasItemTextureRepeat.Mirror);
        };
        Check(canvas.DrawList().Count==2&&canvas.TextureRepeat==CanvasItem.TextureRepeatEnum.Mirror,"StyleBox.Draw and regular RID repeat");
        foreach(var box in new BoxContainer[]{new HBoxContainer(),new VBoxContainer()})
        {
            box.AddChild(new Button());
            var before=box.AddSpacer(true);var after=box.AddSpacer(false);
            Check(box.GetChild(0)==before&&box.GetChild(-1)==after&&before.MouseFilter==Control.MouseFilterEnum.Ignore&&
                (box.Vertical?after.SizeFlagsVertical:after.SizeFlagsHorizontal)==Control.SizeFlags.ExpandFill,
                "spacers expand on their container axis and respect placement");
        }
        var label=new Label{ClipText=true,TextMinimum=()=>new(12,14)};
        label.AddThemeStyleboxOverride("normal",new StyleBoxFlat
        {ContentMarginLeft=2,ContentMarginTop=3,ContentMarginRight=4,ContentMarginBottom=5});
        Near(label.GetMinimumSize(),new(18,22),"ordinary label reserves its style padding without auto-fit");
        Near(label.StyleInsets.Offset,new(2,3),"label text starts inside the style padding");
        label.ResizeFontToFit=true;
        Near(label.GetMinimumSize(),new(18,22),"auto-fit does not add style padding twice");
        label.RemoveThemeStyleboxOverride("normal");
        Near(label.GetMinimumSize(),new(12,14),"removing the style restores the text minimum");
        var rich=new RichTextLabel{Size=new(80,30)};
        rich.AddThemeStyleboxOverride("normal",new StyleBoxFlat
        {BgColor=Colors.Blue,ContentMarginLeft=2,ContentMarginTop=3,ContentMarginRight=4,ContentMarginBottom=5});
        Near(rich.GetMinimumSize(),new(6,8),"ordinary rich label reserves style padding without auto-fit or a font");
        Check(rich.DrawList().Any(r=>r.Color==Colors.Blue&&r.Rect.Size==rich.Size),
            "empty ordinary rich label still paints its normal style");
        Console.WriteLine("PASS scoped custom UI drawing, Tree styles and traversal, theme queries, spacers and label padding");
    }
}
