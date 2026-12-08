namespace Godot;

public class TabContainer:Container
{
    private readonly Dictionary<Control,string> _titles=[];
    private readonly HashSet<Control> _disabled=[];
    private Control? _current;
    private int _hover=-1;
    private bool _tabsVisible=true;
    public TabContainer()
    {
        FocusMode=FocusModeEnum.All;
        MouseExited+=()=>{_hover=-1;QueueRedraw();};
        FocusEntered+=QueueRedraw;FocusExited+=QueueRedraw;
    }
    internal Control[] Pages=>Children.OfType<Control>().ToArray();
    public event Action<long>? TabChanged,TabSelected;
    public int CurrentTab
    {
        get=>Array.IndexOf(Pages,_current);
        set
        {
            var pages=Pages;
            if(value<0||value>=pages.Length)return;
            SelectPage(pages[value],value);
        }
    }
    public bool TabsVisible
    {get=>_tabsVisible;set{if(_tabsVisible!=value){_tabsVisible=value;InvalidateLayout();QueueRedraw();}}}
    public bool UseHiddenTabsForMinSize {get;set;}
    public int GetTabCount()=>Pages.Length;
    public Control GetTabControl(int tab)=>Pages[tab];
    public Control? GetCurrentTabControl()=>_current;
    public string GetTabTitle(int tab)=>Title(Pages[tab]);
    public void SetTabTitle(int tab,string title){_titles[Pages[tab]]=title;InvalidateLayout();QueueRedraw();}
    public void SetTabDisabled(int tab,bool disabled)
    {
        var page=Pages[tab];if(disabled)_disabled.Add(page);else _disabled.Remove(page);
        QueueRedraw();
    }
    public bool IsTabDisabled(int tab)=>_disabled.Contains(Pages[tab]);
    private string Title(Control page)=>_titles.GetValueOrDefault(page,page.Name);
    private void SelectPage(Control page,int index)
    {
        bool changed=_current!=page;
        _current=page;
        foreach(var p in Pages)p.Visible=p==page;
        InvalidateLayout();QueueRedraw();
        TabSelected?.Invoke(index);
        if(changed)TabChanged?.Invoke(index);
    }
    internal void PagesChanged()
    {
        var pages=Pages;
        foreach(var page in _titles.Keys.Where(page=>page.Parent!=this).ToArray())_titles.Remove(page);
        _disabled.RemoveWhere(page=>page.Parent!=this);
        int index=Array.IndexOf(pages,_current);
        if(index<0){_current=pages.Length>0?pages[0]:null;index=pages.Length>0?0:-1;}
        for(int i=0;i<pages.Length;i++)pages[i].Visible=i==index;
        ClearHover();
    }
    private void ClearHover(){_hover=-1;InvalidateLayout();QueueRedraw();}
    private string State(Control page,int index)=>_disabled.Contains(page)?"tab_disabled":page==_current?
        "tab_selected":_hover==index?"tab_hovered":"tab_unselected";
    internal StyleBox? Body=>FindStyleBox("panel");
    private StyleBox? HeaderBackground=>FindStyleBox("tabbar_background");
    internal float HeaderHeight
    {
        get
        {
            if(!TabsVisible||GetTabCount()==0)return 0;
            int px=GetThemeFontSize("font_size");
            var pages=Pages;
            float text=pages.Any(page=>Title(page).Length>0)?FindThemeFont()?.GetHeight(px)??px:0;
            float margins=0;
            foreach(string state in HeaderStates)margins=Math.Max(margins,FindStyleBox(state)?.GetMinimumSize().Y??8);
            var bar=HeaderBackground?.GetMinimumSize()??default;
            return MathF.Ceiling(text+margins+bar.Y);
        }
    }
    private static readonly string[] HeaderStates=["tab_selected","tab_unselected","tab_hovered","tab_disabled"];
    private Rect2[] HeaderRectangles(Control[] pages)
    {
        var rectangles=new Rect2[pages.Length];float height=HeaderHeight;if(height<=0)return rectangles;
        var font=FindThemeFont();int px=GetThemeFontSize("font_size");
        var background=HeaderBackground;
        float y=background?.GetMargin(Side.Top)??0;
        height=MathF.Max(0,height-y-(background?.GetMargin(Side.Bottom)??0));
        float x=(background?.GetMargin(Side.Left)??0)+GetThemeConstant("side_margin");
        float right=Size.X-(background?.GetMargin(Side.Right)??0);
        int separation=GetThemeConstant("tab_separation");
        for(int i=0;i<pages.Length;i++)
        {
            string title=Title(pages[i]);
            float margin=pages[i]==_current||_disabled.Contains(pages[i])?
                FindStyleBox(State(pages[i],i))?.GetMinimumSize().X??20:
                MathF.Max(FindStyleBox("tab_unselected")?.GetMinimumSize().X??20,
                    FindStyleBox("tab_hovered")?.GetMinimumSize().X??0);
            float width=MathF.Ceiling((font?.GetStringSize(title,fontSize:px).X??title.Length*8)+margin);
            rectangles[i]=new(x,y,MathF.Max(0,MathF.Min(width,right-x)),height);
            x+=width+separation;
        }
        return rectangles;
    }
    public override void _GuiInput(InputEvent input)
    {
        if(!TabsVisible)return;
        var pages=Pages;if(pages.Length==0)return;
        if(input is InputEventMouse mouse)
        {
            int index=Array.FindIndex(HeaderRectangles(pages),r=>r.HasPoint(mouse.Position));
            if(_hover!=index){_hover=index;QueueRedraw();}
            if(input is InputEventMouseButton {ButtonIndex:MouseButton.Left,Pressed:true}&&index>=0&&!_disabled.Contains(pages[index]))
            {AcceptEvent();SelectPage(pages[index],index);}
        }
        else if(input is InputEventKey{Pressed:true,Keycode:Key.Left or Key.Right} key)
        {
            int step=key.Keycode==Key.Left?-1:1;
            for(int i=CurrentTab+step;i>=0&&i<pages.Length;i+=step)
                if(!_disabled.Contains(pages[i])){AcceptEvent();SelectPage(pages[i],i);break;}
        }
    }
    internal override void DrawBuiltIn()
    {
        var pages=Pages;
        float height=HeaderHeight;
        var body=new Rect2(0,height,Size.X,Math.Max(0,Size.Y-height));
        if(Body is {} styleBody)DrawStyleBox(styleBody,body);
        else DrawRect(body,new Color(.14f,.14f,.17f));
        if(!TabsVisible)return;
        if(height>0&&HeaderBackground is {} bar)DrawStyleBox(bar,new(0,0,Size.X,height));
        var font=FindThemeFont();int px=GetThemeFontSize("font_size");
        var rectangles=HeaderRectangles(pages);
        for(int i=0;i<pages.Length;i++)
        {
            var r=rectangles[i];
            if(!r.HasArea())continue;
            var state=State(pages[i],i);
            var style=FindStyleBox(state);
            if(style is not null)DrawStyleBox(style,r);
            else DrawRect(r,pages[i]==_current?new Color(.28f,.35f,.44f):new Color(.2f,.22f,.26f));
            if(pages[i]==_current&&HasFocus()&&FindStyleBox("tab_focus") is {} focus)DrawStyleBox(focus,r);
            string title=Title(pages[i]);
            if(font is null||title.Length==0)continue;
            var offset=style?.GetOffset()??new Vector2(10,4);
            var space=r.Size-(style?.GetMinimumSize()??new Vector2(20,8));
            if(space.X<=0)continue;
            string color=pages[i]==_current?"font_selected_color":_disabled.Contains(pages[i])?
                "font_disabled_color":_hover==i?"font_hovered_color":"font_unselected_color";
            DrawString(font,new(r.Position.X+offset.X,r.Position.Y+offset.Y+Math.Max(0,(space.Y-font.GetHeight(px))/2)+font.GetAscent(px)),
                title,width:space.X,fontSize:px,modulate:FindThemeColor(color)??GetThemeColor("font_color"));
        }
    }
}
