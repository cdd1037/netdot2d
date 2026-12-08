namespace Godot;

public class OptionButton:Button
{
    internal override bool UsesHostCaption=>false;
    private readonly PopupMenu _menu=new();
    private int _selected=-1;
    public OptionButton()
    {
        Alignment=HorizontalAlignment.Left;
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
    public void Clear(){_menu.ClosePopup(false);_menu.Clear();Select(-1);}
    public void RemoveItem(int index)
    {
        if(index<0||index>=ItemCount)return;
        _menu.RemoveItem(index);Select(_selected==index?-1:_selected>index?_selected-1:_selected);
    }
    public string GetItemText(int index)=>_menu.GetItemText(index);
    public int GetItemId(int index)=>_menu.GetItemId(index);
    public void SetItemId(int index,int id)=>_menu.SetItemId(index,id);
    public void SetItemDisabled(int index,bool disabled)=>_menu.SetItemDisabled(index,disabled);
    public bool IsItemDisabled(int index)=>_menu.IsItemDisabled(index);
    public int GetSelectedId()=>_selected<0?-1:GetItemId(_selected);
    public void SetItemMetadata(int index,Variant metadata)=>_menu.SetItemMetadata(index,metadata);
    public Variant GetItemMetadata(int index)=>_menu.GetItemMetadata(index);
    public void Select(int index)
    {
        if(index< -1||index>=ItemCount)return;
        _selected=index;Text=index>=0?GetItemText(index):"";
        QueueRedraw();
    }
    public void ShowPopup()
    {
        if(!Disabled&&IsVisibleInTree())_menu.Open(this,_selected,PressedByPointer);
    }
    public override void _ExitTree()=>_menu.ClosePopup(false);
    internal override Vector2 Intrinsic
    {
        get
        {
            if(!FitToLongestItem||FindThemeFont() is not {} font||ItemCount==0)return new(52,28);
            int size=GetThemeFontSize("font_size");
            return new(MathF.Max(52,24+Enumerable.Range(0,ItemCount).Max(i=>font.GetStringSize(GetItemText(i).Replace('\n',' ').Replace('\r',' '),fontSize:size).X)),28);
        }
    }
    internal override void DrawBuiltIn()
    {
        float center=Size.Y/2;
        for(int row=0;row<4;row++)DrawRect(new(Size.X-15+row,center-2+row,7-2*row,1),Colors.White);
        if(Text.Length==0||FindThemeFont() is not {} font)return;
        int px=GetThemeFontSize("font_size");
        float y=(Size.Y-font.GetHeight(px))/2+font.GetAscent(px);
        float width=Math.Max(1,Size.X-24);
        string caption=CaptionFit.Trim(font,Text.Replace('\n',' ').Replace('\r',' '),px,width,TextOverrunBehavior);
        DrawString(font,new(6,y),caption,width:width,fontSize:px,
            modulate:Disabled?FindThemeColor("font_disabled_color")??new Color(.6f,.6f,.6f):GetThemeColor("font_color"));
    }
}
