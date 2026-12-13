namespace Godot;

/// <summary>A themed strip of selectable tabs without content pages.</summary>
public class TabBar : Control
{
    private sealed record Tab(string Title,Texture2D? Icon)
    {
        public bool Disabled {get;set;}
    }
    private static readonly string[] TabStates=["tab_selected","tab_unselected","tab_hovered","tab_disabled"];
    private readonly List<Tab> _tabs=[];
    private int _current=-1,_hover=-1;
    private int FontSize=>GetThemeFontSize("font_size");
    private int IconSeparation=>FindThemeConstant("h_separation")??4;
    private int TabSeparation=>GetThemeConstant("tab_separation");
    public TabBar()
    {
        FocusMode=FocusModeEnum.All;
        MouseExited+=()=>{_hover=-1;QueueRedraw();};
        FocusEntered+=QueueRedraw;FocusExited+=QueueRedraw;
    }
    public event Action<long>? TabChanged,TabSelected;
    public int CurrentTab
    {
        get=>_current;
        set
        {
            if(value< -1||value>=_tabs.Count)return;
            bool changed=_current!=value;
            _current=value;
            InvalidateLayout();QueueRedraw();
            if(value>=0)TabSelected?.Invoke(value);
            if(changed)TabChanged?.Invoke(value);
        }
    }
    public int TabCount=>_tabs.Count;
    public int GetTabCount()=>TabCount;
    public void AddTab(string title="",Texture2D? icon=null)
    {
        _tabs.Add(new(title,icon));
        if(_tabs.Count==1)CurrentTab=0;
        else {InvalidateLayout();QueueRedraw();}
    }
    public string GetTabTitle(int tab)=>_tabs[tab].Title;
    public Texture2D? GetTabIcon(int tab)=>_tabs[tab].Icon;
    public bool IsTabDisabled(int tab)=>_tabs[tab].Disabled;
    public void SetTabDisabled(int tab,bool disabled)
    {
        if(_tabs[tab].Disabled==disabled)return;
        _tabs[tab].Disabled=disabled;
        InvalidateLayout();QueueRedraw();
    }
    private string State(int index)=>_tabs[index].Disabled?"tab_disabled":index==_current?"tab_selected":
        index==_hover?"tab_hovered":"tab_unselected";
    private Vector2 TabSize(int index,Font? font,int size)
    {
        var tab=_tabs[index];
        var content=TabCaption.Measure(font,size,tab.Title,tab.Icon,IconSeparation);
        // Reserve the largest state margins so hovering cannot move the pointer box.
        var margin=Vector2.Zero;
        foreach(var name in TabStates)
        {
            var m=FindStyleBox(name)?.GetMinimumSize()??new Vector2(20,8);
            margin=new(Math.Max(margin.X,m.X),Math.Max(margin.Y,m.Y));
        }
        return (content+margin).Ceil();
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            if(_tabs.Count==0)return default;
            var font=FindThemeFont();int size=FontSize;
            Vector2 total=new((_tabs.Count-1)*TabSeparation,0);
            for(int i=0;i<_tabs.Count;i++)
            {
                var item=TabSize(i,font,size);
                total=new(total.X+item.X,Math.Max(total.Y,item.Y));
            }
            return total+(FindStyleBox("tabbar_background")?.GetMinimumSize()??default);
        }
    }
    private Rect2 TabRect(float x,float width,float height,StyleBox? background)
    {
        var offset=background?.GetOffset()??default;
        var minimum=background?.GetMinimumSize()??default;
        return new(x+offset.X,offset.Y,width,Math.Max(0,Math.Min(Size.Y,height)-minimum.Y));
    }
    public override void _GuiInput(InputEvent input)
    {
        if(input is InputEventMouse mouse)
        {
            var background=FindStyleBox("tabbar_background");
            var font=FindThemeFont();int size=FontSize;
            int index=-1;float x=0,height=Intrinsic.Y;
            for(int i=0;i<_tabs.Count;i++)
            {
                float width=TabSize(i,font,size).X;
                if(new Rect2(Vector2.Zero,Size).HasPoint(mouse.Position)&&TabRect(x,width,height,background).HasPoint(mouse.Position)){index=i;break;}
                x+=width+TabSeparation;
            }
            if(_hover!=index){_hover=index;QueueRedraw();}
            if(index>=0&&!_tabs[index].Disabled&&input is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:true})
                {CurrentTab=index;AcceptEvent();}
        }
        else if(input is InputEventKey {Pressed:true,Keycode:Key.Left or Key.Right} key)
        {
            int step=key.Keycode==Key.Right?1:-1;
            for(int i=_current+step;i>=0&&i<_tabs.Count;i+=step)
                if(!_tabs[i].Disabled){CurrentTab=i;AcceptEvent();break;}
        }
    }
    internal override void DrawBuiltIn()
    {
        var background=FindStyleBox("tabbar_background");
        var bounds=new Rect2(Vector2.Zero,Size);
        int start=DrawCommandCount;
        if(background is not null)DrawStyleBox(background,bounds);
        var font=FindThemeFont();int size=FontSize;float x=0,height=Intrinsic.Y;
        for(int i=0;i<_tabs.Count;i++)
        {
            var tab=_tabs[i];
            float width=TabSize(i,font,size).X;
            var rect=TabRect(x,width,height,background);
            var style=FindStyleBox(State(i));
            if(style is null)DrawRect(rect,i==_current?new(.28f,.35f,.44f):new(.2f,.22f,.26f));
            else DrawStyleBox(style,rect);
            if(i==_current&&HasFocus()&&FindStyleBox("tab_focus") is {} focus)DrawStyleBox(focus,rect);
            string color=tab.Disabled?"font_disabled_color":i==_current?"font_selected_color":
                _hover==i?"font_hovered_color":"font_unselected_color";
            TabCaption.Draw(this,rect,style,font,size,tab.Title,tab.Icon,IconSeparation,
                FindThemeColor(color)??GetThemeColor("font_color"),
                TabCaption.IconTint(this,i==_current,tab.Disabled,_hover==i));
            x+=width+TabSeparation;
        }
        ClipDrawCommandsFrom(start,bounds);
    }
}

internal static class TabCaption
{
    internal static Vector2 Measure(Font? font,int size,string title,Texture2D? icon,int separation)
    {
        var art=icon?.GetSize()??default;
        var text=title.Length==0?Vector2.Zero:font?.GetStringSize(title,fontSize:size)??new(title.Length*8,size);
        return new(text.X+art.X+(icon is not null&&title.Length>0?separation:0),Math.Max(text.Y,art.Y));
    }
    // Godot keeps the selected icon tint even if the selected tab is disabled.
    internal static Color IconTint(Control control,bool selected,bool disabled,bool hovered)=>control.GetThemeColor(
        selected?"icon_selected_color":disabled?"icon_disabled_color":hovered?"icon_hovered_color":"icon_unselected_color");

    internal static void Draw(Control control,Rect2 rect,StyleBox? style,Font? font,int size,string title,
        Texture2D? icon,int separation,Color color,Color iconTint)
    {
        var offset=style?.GetOffset()??new Vector2(10,4);
        var space=rect.Size-(style?.GetMinimumSize()??new Vector2(20,8));
        if(space.X<=0||space.Y<=0)return;
        var origin=rect.Position+offset;
        if(icon is not null&&icon.GetSize() is {X:>0,Y:>0} art)
        {
            art*=Math.Min(1,Math.Min(space.X/art.X,space.Y/art.Y));
            control.DrawTextureRect(icon,new(origin.X,origin.Y+(space.Y-art.Y)/2,art.X,art.Y),false,iconTint);
            float advance=art.X+separation;
            origin.X+=advance;space.X-=advance;
        }
        if(font is not null&&title.Length>0&&space.X>0)
            TextOutline.Resolve(control).Draw(control,font,
                new(origin.X,origin.Y+Math.Max(0,(space.Y-font.GetHeight(size))/2)+font.GetAscent(size)),
                title,size,color,space.X);
    }
}
