namespace Godot;

public class OptionButton:Button
{
    internal override bool UsesHostCaption=>false;
    private readonly PopupMenu _menu=new();
    private int _selected=-1;
    public OptionButton()
    {
        Alignment=HorizontalAlignment.Left;
        ToggleMode=true;
        ActionMode=ActionModeEnum.Press;
        _menu.ThemeParent=this;
        _menu.VisibilityChanged+=()=>SetPressedNoSignal(_menu.IsPopupVisible);
        VisibilityChanged+=()=>{if(!IsVisibleInTree())_menu.ClosePopup(false);};
        Pressed+=()=>
        {
            if(_menu.IsPopupVisible)_menu.ClosePopup(pointer:PressedByPointer);
            else if(!OpenPopup(PressedByPointer,PressedByPointer&&ActionMode==ActionModeEnum.Press))SetPressedNoSignal(false);
        };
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
    public void Clear(){_menu.ClosePopup(false);_menu.Clear();Select(-1);InvalidateLayout();}
    public void RemoveItem(int index)
    {
        if(index<0||index>=ItemCount)return;
        _menu.RemoveItem(index);Select(_selected==index?-1:_selected>index?_selected-1:_selected);
        InvalidateLayout();
    }
    public string GetItemText(int index)=>_menu.GetItemText(index);
    public int GetItemId(int index)=>_menu.GetItemId(index);
    public int GetItemIndex(int id)=>_menu.GetItemIndex(id);
    public void SetItemId(int index,int id)=>_menu.SetItemId(index,id);
    public void SetItemDisabled(int index,bool disabled)=>_menu.SetItemDisabled(index,disabled);
    public bool IsItemDisabled(int index)=>_menu.IsItemDisabled(index);
    public void AddSeparator(string text=""){_menu.AddSeparator(text);InvalidateLayout();}
    public bool IsItemSeparator(int index)=>_menu.IsItemSeparator(index);
    public bool HasSelectableItems()=>GetSelectableItem()>=0;
    public int GetSelectableItem(bool fromLast=false)
    {
        for(int step=0;step<ItemCount;step++)
        {
            int index=fromLast?ItemCount-1-step:step;
            if(_menu.IsItemSelectable(index)&&!_menu.IsItemDisabled(index)&&!_menu.IsItemSeparator(index))return index;
        }
        return -1;
    }
    public Variant GetSelectedMetadata()=>_selected<0?default:GetItemMetadata(_selected);
    public int GetSelectedId()=>_selected<0?-1:GetItemId(_selected);
    public void SetItemMetadata(int index,Variant metadata)=>_menu.SetItemMetadata(index,metadata);
    public Variant GetItemMetadata(int index)=>_menu.GetItemMetadata(index);
    public void Select(int index)
    {
        if(index< -1||index>=ItemCount)return;
        _selected=index;Text=index>=0?GetItemText(index):"";Icon=index>=0?GetItemIcon(index):null;
        QueueRedraw();
    }
    public void ShowPopup()=>OpenPopup(false);
    private bool OpenPopup(bool mouse,bool openingPress=false)=>
        !Disabled&&IsVisibleInTree()&&_menu.Open(this,_selected,mouse,openingPress);
    public override void _ExitTree()=>_menu.ClosePopup(false);
    private Color StateColor()
    {
        string key=GetDrawMode() switch
        {
            DrawMode.Pressed=>"font_pressed_color",
            DrawMode.Hover=>"font_hover_color",
            DrawMode.HoverPressed=>"font_hover_pressed_color",
            DrawMode.Disabled=>"font_disabled_color",
            _=>HasVisibleFocus()?"font_focus_color":"font_color"
        };
        return FindThemeColor(key)??(Disabled?new Color(.6f,.6f,.6f):GetThemeColor("font_color"));
    }
    protected override Vector2 UnstyledButtonPadding=>new(12,0);
    private Vector2 ArrowSize=>FindThemeIcon("arrow")?.GetSize()??new Vector2(7,4);
    private int ArrowGap=>Math.Max(0,FindThemeConstant("h_separation")??4);
    internal override Vector2 Intrinsic
    {
        get
        {
            var content=Vector2.Zero;
            if(FitToLongestItem)
            {
                for(int i=0;i<ItemCount;i++)
                {
                    var item=MeasureButtonContent(GetItemText(i),GetItemIcon(i));
                    content=new(MathF.Max(content.X,item.X),MathF.Max(content.Y,item.Y));
                }
            }
            else content=MeasureButtonContent(Text,Icon);
            var arrow=ArrowSize;
            var size=ButtonPadding+new Vector2(content.X+arrow.X+ArrowGap,MathF.Max(content.Y,arrow.Y));
            if(FitToLongestItem)size.X=MathF.Max(size.X,_menu.ContentMinimumWidth);
            return size;
        }
    }
    public void SetItemText(int index,string label)
    {
        _menu.SetItemText(index,label);
        if(index==_selected)Text=label;
        InvalidateLayout();
    }
    internal override void DrawBuiltIn()
    {
        float center=Size.Y/2;
        var content=ButtonContentArea(UnstyledButtonPadding);
        var offset=content.Position;
        var room=content.Size;
        float space=ArrowSize.X+ArrowGap;
        var color=StateColor();
        if(FindThemeIcon("arrow") is {} arrow)
        {
            int margin=GetThemeConstant("arrow_margin");
            var size=arrow.GetSize();
            DrawTexture(arrow,new(Size.X-size.X-margin,(int)MathF.Abs((Size.Y-size.Y)/2)),
                GetThemeConstant("modulate_arrow")!=0?color:Colors.White);
        }
        else for(int row=0;row<4;row++)DrawRect(new(offset.X+room.X-7+row,center-2+row,7-2*row,1),color);
        if(Text.Length==0||FindThemeFont() is not {} font)return;
        int px=GetThemeFontSize("font_size");
        float y=offset.Y+(room.Y-font.GetHeight(px))/2+font.GetAscent(px);
        var inset=CaptionIconInsets(new(room.X-space,room.Y));
        offset.X+=inset.X;
        float width=room.X-space-inset.X-inset.Y;
        if(width<=0)return;
        string caption=CaptionFit.Trim(font,Text.Replace('\n',' ').Replace('\r',' '),px,width,TextOverrunBehavior);
        DrawString(font,new(offset.X,y),caption,Alignment,width,px,
            modulate:color);
    }
}
