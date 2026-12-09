namespace Godot;

public class OptionButton:Button
{
    internal override bool UsesHostCaption=>false;
    private readonly PopupMenu _menu=new();
    private int _selected=-1;
    public OptionButton()
    {
        Alignment=HorizontalAlignment.Left;
        _menu.ThemeParent=this;
        Pressed+=ShowPopup;
        _menu.IndexPressed+=index=>
        {
            bool emit=(int)index!=_selected||AllowReselect;
            Select((int)index);
            if(emit)ItemSelected?.Invoke(index);
        };
    }
    public event Action<long>? ItemSelected;
    public bool AllowReselect {get;set;}
    private bool _fit=true;
    public bool FitToLongestItem {get=>_fit;set{if(_fit!=value){_fit=value;InvalidateLayout();}}}
    public int Selected {get=>_selected;set=>Select(value);}
    public int ItemCount=>_menu.ItemCount;
    public PopupMenu GetPopup()=>_menu;
    public void AddItem(string label,int id=-1)
    {
        _menu.AddItem(label,id);InvalidateLayout();
        if(_selected<0&&ItemCount==1)Select(0);
    }
    public void AddIconItem(Texture2D texture,string label,int id=-1)
    {
        _menu.AddIconItem(texture,label,id);InvalidateLayout();
        if(_selected<0&&ItemCount==1)Select(0);
    }
    public Texture2D? GetItemIcon(int index)=>_menu.GetItemIcon(index);
    public void SetItemIcon(int index,Texture2D? icon)
    {
        _menu.SetItemIcon(index,icon);
        if(index==_selected)Icon=icon;
        InvalidateLayout();
    }
    public void Clear(){_menu.ClosePopup(false);_menu.Clear();Select(-1);}
    public void RemoveItem(int index)
    {
        if(index<0||index>=ItemCount)return;
        _menu.RemoveItem(index);Select(_selected==index?-1:_selected>index?_selected-1:_selected);
    }
    public string GetItemText(int index)=>_menu.GetItemText(index);
    public int GetItemId(int index)=>_menu.GetItemId(index);
    public int GetItemIndex(int id)=>_menu.GetItemIndex(id);
    public void SetItemId(int index,int id)=>_menu.SetItemId(index,id);
    public void SetItemDisabled(int index,bool disabled)=>_menu.SetItemDisabled(index,disabled);
    public bool IsItemDisabled(int index)=>_menu.IsItemDisabled(index);
    public int GetSelectedId()=>_selected<0?-1:GetItemId(_selected);
    public void SetItemMetadata(int index,Variant metadata)=>_menu.SetItemMetadata(index,metadata);
    public Variant GetItemMetadata(int index)=>_menu.GetItemMetadata(index);
    public void Select(int index)
    {
        if(index< -1||index>=ItemCount)return;
        _selected=index;Text=index>=0?GetItemText(index):"";Icon=index>=0?GetItemIcon(index):null;
        QueueRedraw();
    }
    public void ShowPopup()
    {
        if(!Disabled&&IsVisibleInTree())_menu.Open(this,_selected,PressedByPointer);
    }
    public override void _ExitTree()=>_menu.ClosePopup(false);
    private Color StateColor()
    {
        string key=GetDrawMode() switch
        {
            DrawMode.Pressed=>"font_pressed_color",
            DrawMode.Hover=>"font_hover_color",
            DrawMode.HoverPressed=>"font_hover_pressed_color",
            DrawMode.Disabled=>"font_disabled_color",
            _=>HasFocus()?"font_focus_color":"font_color"
        };
        return FindThemeColor(key)??(Disabled?new Color(.6f,.6f,.6f):GetThemeColor("font_color"));
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            if(FindThemeIcon("arrow") is {} arrow)
            {
                var baseSize=base.Intrinsic;
                var arrowSize=arrow.GetSize();
                float width=0,height=0;
                if(FindThemeFont() is {} currentFont)
                {
                    int px=GetThemeFontSize("font_size");
                    if(FitToLongestItem)
                    {
                        for(int i=0;i<ItemCount;i++)
                        {
                            var label=GetItemText(i).Replace('\n',' ').Replace('\r',' ');
                            var measured=currentFont.GetStringSize(label,fontSize:px);
                            width=MathF.Max(width,measured.X);height=MathF.Max(height,measured.Y);
                        }
                    }
                    else
                    {
                        var measured=currentFont.GetStringSize(Text.Replace('\n',' ').Replace('\r',' '),fontSize:px);
                        width=measured.X;height=measured.Y;
                    }
                }
                return new(baseSize.X+width+arrowSize.X+Math.Max(0,GetThemeConstant("h_separation")),
                    baseSize.Y+MathF.Max(height,arrowSize.Y));
            }
            if(!FitToLongestItem||FindThemeFont() is not {} font||ItemCount==0)return new(52,28);
            int size=GetThemeFontSize("font_size");
            return new(MathF.Max(52,24+Enumerable.Range(0,ItemCount).Max(i=>font.GetStringSize(GetItemText(i).Replace('\n',' ').Replace('\r',' '),fontSize:size).X)),28);
        }
    }
    internal override void DrawBuiltIn()
    {
        float center=Size.Y/2;
        float space=24;
        var color=StateColor();
        if(FindThemeIcon("arrow") is {} arrow)
        {
            int margin=GetThemeConstant("arrow_margin");
            var size=arrow.GetSize();
            DrawTexture(arrow,new(Size.X-size.X-margin,(int)MathF.Abs((Size.Y-size.Y)/2)),
                GetThemeConstant("modulate_arrow")!=0?color:Colors.White);
            space=size.X+Math.Max(0,margin)+Math.Max(0,GetThemeConstant("h_separation"))+6;
        }
        else for(int row=0;row<4;row++)DrawRect(new(Size.X-15+row,center-2+row,7-2*row,1),Colors.White);
        if(Text.Length==0||FindThemeFont() is not {} font)return;
        int px=GetThemeFontSize("font_size");
        float y=(Size.Y-font.GetHeight(px))/2+font.GetAscent(px);
        float width=Math.Max(1,Size.X-space);
        string caption=CaptionFit.Trim(font,Text.Replace('\n',' ').Replace('\r',' '),px,width,TextOverrunBehavior);
        DrawString(font,new(6,y),caption,width:width,fontSize:px,
            modulate:color);
    }
}
