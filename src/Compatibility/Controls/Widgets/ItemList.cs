using System.Globalization;
namespace Godot;

public class ItemList:Control
{
    internal override bool ClipsBuiltInDrawing=>true;
    public enum SelectModeEnum { Single,Multi,Toggle }
    private sealed class Item(string text,Texture2D? icon,bool selectable)
    {
        public string Text=text,Tooltip="";
        public Texture2D? Icon=icon;
        public bool Selectable=selectable,Disabled,Selected,TooltipEnabled=true;
        public Variant Metadata;
    }
    private readonly List<Item> _items=[];
    private readonly VScrollBar _scroll=new() { ManagedByOwner=true, Visible=false };
    private int _current=-1,_anchor=-1;
    private Vector2? _pointerPosition;
    private int FontSize=>GetThemeFontSize("font_size");
    private long _themeLayout=-1;
    private (ulong Owner,long Shared,long Local) _layoutStamp;
    private const float FallbackMargin=4;
    private StyleBox? ListStyle=>FindStyleBox("panel");
    private Vector2 PanelOrigin=>ListStyle?.GetOffset()??new(FallbackMargin,FallbackMargin);
    private Vector2 PanelMargins=>ListStyle?.GetMinimumSize()??new(2*FallbackMargin,2*FallbackMargin);
    protected float PanelMargin(Side side)=>ListStyle?.GetMargin(side)??FallbackMargin;
    private Rect2 ContentBox=>new(PanelOrigin,(Size-PanelMargins).Max(Vector2.Zero));
    public SelectModeEnum SelectMode {get;set;}
    public bool AllowReselect {get;set;}
    public bool AllowRmbSelect {get;set;}
    public TextServer.OverrunBehavior TextOverrunBehavior {get;set;}
    public Vector2I FixedIconSize {get;set;}
    public int ItemCount=>_items.Count;
    public new static class SignalName
    {
        public const string ItemActivated="item_activated",MouseEntered=Control.SignalName.MouseEntered,MouseExited=Control.SignalName.MouseExited;
    }
    protected override bool DispatchGeneratedSignal(string name,object?[] args)
    {
        if(name==SignalName.ItemActivated&&args.Length==1)
        {
            switch(args[0])
            {
                case int i:ItemActivated?.Invoke(i);return true;
                case long l:ItemActivated?.Invoke(l);return true;
                case Variant v when v.VariantType==Variant.Type.Int:ItemActivated?.Invoke(v.AsInt64());return true;
            }
        }
        return base.DispatchGeneratedSignal(name,args);
    }
    public event Action<long>? ItemSelected,ItemActivated;
    public event Action<long,bool>? MultiSelected;
    public ItemList()
    {
        FocusMode=FocusModeEnum.All;
        AddChild(_scroll);
        _scroll.ValueChanged+=_=>QueueRedraw();
        Resized+=LayoutItems;
        FocusEntered+=QueueRedraw; FocusExited+=QueueRedraw;
        MouseExited+=()=>{_pointerPosition=null;QueueRedraw();};
    }
    protected float RowHeight
    {
        get
        {
            float height=FontSize;
            if(FindThemeFont() is {} font)height=font.GetHeight(FontSize);
            return MathF.Ceiling(MathF.Max(height,FixedIconSize.Y))+(FindThemeConstant("v_separation")??4);
        }
    }
    protected virtual bool HasVariableRows=>false;
    protected virtual bool DrawsItemCaption(int index)=>true;
    protected virtual float ItemRowHeight(int index,float standard)=>standard;
    private float RowTop(int index,float standard)
    {
        if(!HasVariableRows)return index*standard;
        float top=0;
        for(int i=0;i<index;i++)top+=ItemRowHeight(i,standard);
        return top;
    }
    private int RowAt(float offset,float standard)
    {
        if(!HasVariableRows)return (int)MathF.Floor(offset/standard);
        if(offset<0)return -1;
        float bottom=0;
        for(int i=0;i<ItemCount;i++)
        {
            bottom+=ItemRowHeight(i,standard);
            if(offset<bottom)return i;
        }
        return ItemCount;
    }
    public float ContentHeight=>RowTop(ItemCount,RowHeight)+PanelMargins.Y;
    private Rect2 _rowBox;
    private Rect2 RowBox
    {
        get
        {
            if(_themeLayout!=Godot.Theme.VisualRevision||_layoutStamp!=LayoutStamp(this))LayoutItems();
            return _rowBox;
        }
    }
    private void LayoutItems()
    {
        _themeLayout=Godot.Theme.VisualRevision;
        var content=ContentBox;
        var bars=ScrollbarLayout.Bounds(this,content);
        float width=Math.Min(bars.Size.X,_scroll.Thickness);
        _scroll.Place(new(bars.End.X-width,bars.Position.Y,width,bars.Size.Y));
        _scroll.Page=content.Size.Y;
        _scroll.MaxValue=RowTop(ItemCount,RowHeight);
        bool show=_scroll.Page>0&&_scroll.ScrollLimit>0;
        _scroll.Visible=show;
        float barGap=show?width+Math.Max(0,GetThemeConstant("scrollbar_h_separation")):0;
        float right=Math.Min(content.End.X,bars.End.X-barGap);
        _rowBox=new(content.Position,new Vector2(Math.Max(0,right-content.Position.X),content.Size.Y));
        if(!show)_scroll.Value=0;
        _layoutStamp=LayoutStamp(this);
        QueueRedraw();
    }
    public VScrollBar GetVScrollBar(){_ = RowBox;return _scroll;}
    protected int CurrentItem=>_current;
    protected void ResetCursor(){_current=_anchor=-1;QueueRedraw();}
    public int AddItem(string text,Texture2D? icon=null,bool selectable=true)
    {_items.Add(new(text,icon,selectable));LayoutItems();return _items.Count-1;}
    public void Clear(){_items.Clear();_current=_anchor=-1;_scroll.Value=0;LayoutItems();}
    public void RemoveItem(int index)
    {
        if(!Valid(index))return;
        _items.RemoveAt(index);
        _current=AfterRemoval(_current,index);_anchor=AfterRemoval(_anchor,index);LayoutItems();
    }
    private static int AfterRemoval(int cursor,int index)=>cursor==index?-1:cursor>index?cursor-1:cursor;
    private bool Valid(int i)=>i>=0&&i<ItemCount;
    private bool CanSelect(int i)=>Valid(i)&&_items[i].Selectable&&!_items[i].Disabled;
    public void SetItemMetadata(int index,Variant metadata)=>_items[index].Metadata=metadata;
    public Variant GetItemMetadata(int index)=>_items[index].Metadata;
    public string GetItemText(int index)=>_items[index].Text;
    public void SetItemText(int index,string text)
    {
        _items[index].Text=text;
        if(HasVariableRows)LayoutItems();else QueueRedraw();
    }
    public Texture2D? GetItemIcon(int index)=>_items[index].Icon;
    public void SetItemIcon(int index,Texture2D? icon){_items[index].Icon=icon;QueueRedraw();}
    protected virtual float LeadingItemInset(int index)=>0;
    protected virtual (float Start,float End) ItemHorizontalInsets=>(PanelMargin(Side.Left)+2,PanelMargin(Side.Right)+2);
    protected virtual float ItemIconGap=>Math.Max(0,FindThemeConstant("icon_margin")??4);
    protected Vector2 MeasureItemIcon(Texture2D icon,float rowHeight)
    {
        var size=FixedIconSize.X>0&&FixedIconSize.Y>0?new Vector2(FixedIconSize.X,FixedIconSize.Y):icon.GetSize();
        return size.Y>rowHeight-4?size*(Math.Max(0,rowHeight-4)/size.Y):size;
    }
    public void SetItemTooltip(int index,string tooltip)=>_items[index<0?_items.Count+index:index].Tooltip=tooltip;
    public string GetItemTooltip(int index)=>_items[index].Tooltip;
    public bool IsItemTooltipEnabled(int index)=>Valid(index)&&_items[index].TooltipEnabled;
    public void SetItemTooltipEnabled(int index,bool enable)
    {
        if(index<0)index+=ItemCount;
        _items[index].TooltipEnabled=enable;
    }
    protected virtual bool UseItemTextAsTooltip=>true;
    public override string _GetTooltip(Vector2 atPosition)
    {
        int index=GetItemAtPosition(atPosition,exact:true);
        if(index>=0)
        {
            var item=_items[index];
            if(!item.TooltipEnabled)return "";
            if(item.Tooltip.Length!=0)return item.Tooltip;
            if(UseItemTextAsTooltip&&item.Text.Length!=0)return item.Text;
        }
        return base._GetTooltip(atPosition);
    }
    public void SetItemDisabled(int index,bool disabled){_items[index].Disabled=disabled;QueueRedraw();}
    public void SetItemSelectable(int index,bool selectable){_items[index].Selectable=selectable;QueueRedraw();}
    public bool IsItemDisabled(int index)=>_items[index].Disabled;
    public bool IsItemSelectable(int index)=>_items[index].Selectable;
    public bool IsSelected(int index)=>Valid(index)&&_items[index].Selected;
    public void Deselect(int index){if(Valid(index)){_items[index].Selected=false;QueueRedraw();}}
    public void DeselectAll(){foreach(var i in _items)i.Selected=false;QueueRedraw();}
    public void Select(int index,bool single=true)
    {
        if(!CanSelect(index))return;
        if(single||SelectMode==SelectModeEnum.Single)DeselectAll();
        _items[index].Selected=true;_current=_anchor=index;QueueRedraw();
    }
    public int[] GetSelectedItems()=>Enumerable.Range(0,ItemCount).Where(IsSelected).ToArray();
    public Rect2 GetItemRect(int index,bool expand=true)
    {
        if(!Valid(index))return default;
        float standard=RowHeight;
        var box=RowBox;
        return new(box.Position.X,box.Position.Y+RowTop(index,standard),box.Size.X,ItemRowHeight(index,standard));
    }
    public int GetItemAtPosition(Vector2 atPosition,bool exact=false)
    {
        if(ItemCount==0)return -1;
        var box=RowBox;
        if(exact&&!box.HasPoint(atPosition))return -1;
        int index=RowAt(atPosition.Y-box.Position.Y+(float)_scroll.Value,RowHeight);
        return exact?(Valid(index)?index:-1):Math.Clamp(index,0,ItemCount-1);
    }
    public void EnsureCurrentIsVisible()
    {
        if(!Valid(_current))return;
        float standard=RowHeight;
        double top=RowTop(_current,standard),bottom=top+ItemRowHeight(_current,standard);
        if(top<_scroll.Value)_scroll.Value=top;
        if(bottom>_scroll.Value+_scroll.Page)_scroll.Value=bottom-_scroll.Page;
    }
    public override void _GuiInput(InputEvent input)
    {
        if(input is InputEventMouseMotion motion)
        {
            var previous=_pointerPosition is {} point?GetItemAtPosition(point,true):-1;
            _pointerPosition=motion.Position;
            if(previous!=GetItemAtPosition(motion.Position,true))QueueRedraw();
            return;
        }
        if(input is InputEventMouseButton {Pressed:true} mouse)
        {
            if(mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                if(_scroll.Visible)
                {
                    _scroll.Value+=(mouse.ButtonIndex==MouseButton.WheelDown?1:-1)*mouse.Factor*Math.Max(RowHeight,_scroll.Page/8);
                    AcceptEvent();
                }
                return;
            }
            if(mouse.ButtonIndex!=MouseButton.Left&&!(AllowRmbSelect&&mouse.ButtonIndex==MouseButton.Right))return;
            int index=GetItemAtPosition(mouse.Position,true);
            if(!CanSelect(index))return;
            AcceptEvent();
            Choose(index,mouse.CtrlPressed||mouse.MetaPressed,mouse.ShiftPressed);
            if(mouse.DoubleClick&&mouse.ButtonIndex==MouseButton.Left&&Valid(index))ItemActivated?.Invoke(index);
            return;
        }
        if(input is not InputEventKey {Pressed:true} key)return;
        if(key.IsActionPressed("ui_accept",exactMatch:true)&&CanSelect(_current))
        {AcceptEvent();ItemActivated?.Invoke(_current);return;}
        if(ItemCount==0)return;
        // Keep Shift navigation for range selection while honoring the binding table.
        bool Action(string name)=>key.IsActionPressed(name,allowEcho:true);
        bool up=Action("ui_up"),down=Action("ui_down"),home=Action("ui_home"),end=Action("ui_end"),
            pageUp=Action("ui_page_up"),pageDown=Action("ui_page_down");
        if(!up&&!down&&!home&&!end&&!pageUp&&!pageDown)return;
        int step=up||end||pageUp?-1:1;
        float standard=RowHeight;
        int page=Math.Max(1,(int)(_scroll.Page/standard));
        int target=home?0:end?ItemCount-1:pageUp||pageDown
            ?HasVariableRows&&_current>=0
                ?RowAt(RowTop(_current,standard)+step*(float)_scroll.Page,standard):_current+step*page
            :_current+step;
        target=Math.Clamp(target,0,ItemCount-1);
        while(Valid(target)&&!CanSelect(target))target+=step;
        if(CanSelect(target))
        {
            if(SelectMode==SelectModeEnum.Single||key.ShiftPressed)Choose(target,false,key.ShiftPressed);
            else{_current=target;QueueRedraw();}
            EnsureCurrentIsVisible();
        }
        AcceptEvent();
    }
    private void Choose(int index,bool modifier,bool extend)
    {
        if(SelectMode==SelectModeEnum.Single)
        {
            bool notify=!IsSelected(index)||AllowReselect;
            Select(index);if(notify)ItemSelected?.Invoke(index);return;
        }
        if(SelectMode==SelectModeEnum.Toggle||modifier)
        {
            SetSelectedByUser(index,!IsSelected(index));_anchor=index;
        }
        else if(extend&&Valid(_anchor))
        {
            int lo=Math.Min(_anchor,index),hi=Math.Max(_anchor,index);
            for(int i=0;i<ItemCount;i++)if(CanSelect(i))SetSelectedByUser(i,i>=lo&&i<=hi);
        }
        else
        {
            for(int i=0;i<ItemCount;i++)SetSelectedByUser(i,i==index);
            _anchor=index;
        }
        _current=index;QueueRedraw();
    }
    private void SetSelectedByUser(int index,bool on)
    {
        if(_items[index].Selected==on)return;
        _items[index].Selected=on;MultiSelected?.Invoke(index,on);
    }

    protected virtual StyleBox? ItemHighlight(bool selected,bool hovered)
    {
        if(hovered&&selected&&HasFocus()&&FindStyleBox("hovered_selected_focus") is {} combinedFocus)return combinedFocus;
        if(hovered&&selected&&FindStyleBox("hovered_selected") is {} combined)return combined;
        if(!selected)return hovered?FindStyleBox("hovered"):null;
        return (HasFocus()?FindStyleBox("selected_focus"):null)??FindStyleBox("selected");
    }
    protected virtual Color ItemTextColor(bool disabled,bool selected,bool hovered)
    {
        if(disabled)return FindThemeColor("font_disabled_color")??new Color(.55f,.55f,.55f);
        var ink=selected?GetThemeColor("font_selected_color"):GetThemeColor("font_color");
        return hovered?FindThemeColor(selected?"font_hovered_selected_color":"font_hovered_color")??ink:ink;
    }

    internal override void DrawBuiltIn()
    {
        var box=RowBox;
        var bounds=new Rect2(Vector2.Zero,Size);
        if(FindStyleBox("panel") is {} panel)DrawStyleBox(panel,bounds);
        else DrawRect(bounds,new Color(.105f,.13f,.16f));
        float offset=(float)_scroll.Value,standard=RowHeight;
        var font=FindThemeFont();
        var outline=TextOutline.Resolve(this);
        int firstCommand=DrawCommandCount;
        int hover=_pointerPosition is {} pointer?GetItemAtPosition(pointer,true):-1;
        var (start,end)=ItemHorizontalInsets;
        float right=box.End.X-Math.Max(0,end-PanelMargin(Side.Right));
        float iconGap=ItemIconGap;
        int first=Math.Max(0,RowAt(offset,standard));
        float top=box.Position.Y+RowTop(first,standard)-offset;
        for(int i=first;i<ItemCount;i++)
        {
            float y=HasVariableRows?top:box.Position.Y+i*standard-offset;
            if(y>=box.End.Y)break;
            float row=ItemRowHeight(i,standard);
            top+=row;
            var item=_items[i];float x=start+LeadingItemInset(i);
            bool hovered=i==hover;
            var highlight=new Rect2(box.Position.X,y,box.Size.X,row);
            if(ItemHighlight(item.Selected,hovered) is {} selection)DrawStyleBox(selection,highlight);
            else if(item.Selected)DrawRect(highlight,new Color(.22f,.36f,.5f));
            if(item.Icon is {} icon&&icon.GetWidth()>0&&icon.GetHeight()>0)
            {
                var iconSize=MeasureItemIcon(icon,row);
                DrawTextureRect(icon,new(x,y+(row-iconSize.Y)/2,iconSize.X,iconSize.Y),false,
                    item.Disabled?new Color(1,1,1,.5f):Colors.White);
                x+=iconSize.X+iconGap;
            }
            if(font is not null&&item.Text.Length>0&&DrawsItemCaption(i))
            {
                float available=right-x;
                if(available<=0)continue;
                string text=Trim(font,item.Text.Replace("\n"," ").Replace("\r"," "),available);
                if(text.Length==0)continue;
                float baseline=y+(row-font.GetHeight(FontSize))/2+font.GetAscent(FontSize);
                outline.Draw(this,font,new(x,baseline),text,FontSize,
                    ItemTextColor(item.Disabled,item.Selected,hovered),available);
            }
        }
        ClipDrawCommandsFrom(firstCommand,box);
    }
    private string Trim(Font font,string text,float width)
    {
        if(TextOverrunBehavior==TextServer.OverrunBehavior.NoTrimming||font.GetStringSize(text,fontSize:FontSize).X<=width)return text;
        string suffix=TextOverrunBehavior>=TextServer.OverrunBehavior.TrimEllipsis?"…":"";
        if(suffix.Length>0&&font.GetStringSize(suffix,fontSize:FontSize).X>width)return "";
        int[] starts=StringInfo.ParseCombiningCharacters(text);
        int low=0,high=starts.Length;
        while(low<high)
        {
            int mid=(low+high+1)/2,cut=mid==starts.Length?text.Length:starts[mid];
            if(font.GetStringSize(text[..cut]+suffix,fontSize:FontSize).X<=width)low=mid;else high=mid-1;
        }
        string head=text[..(low==starts.Length?text.Length:starts[low])];
        if(TextOverrunBehavior is TextServer.OverrunBehavior.TrimWord or TextServer.OverrunBehavior.TrimWordEllipsis or TextServer.OverrunBehavior.TrimWordEllipsisForce)
        {int space=head.LastIndexOf(' ');if(space>0)head=head[..space];}
        return head+suffix;
    }
}
