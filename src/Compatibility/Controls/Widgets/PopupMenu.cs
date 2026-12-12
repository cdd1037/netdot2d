namespace Godot;

/// <summary>A transient popup inside the runtime window; never relaxes input routing outside that window.</summary>
public class PopupMenu:ItemList
{
    private CanvasLayer? _overlay;
    internal Window? FocusWindow {get;private set;}
    private Control? _anchor,_previousThemeParent;
    private readonly List<int> _ids=[];
    private readonly List<int> _separators=[];
    private readonly HashSet<int> _checkable=[],_checked=[],_radio=[];
    private int _requestedFocus=-1;
    private bool _openingPress,_itemPress;
    private long _openedAt;
    internal Control? Anchor=>_anchor;
    public event Action<long>? IdPressed,IndexPressed;
    public event Action? AboutToPopup;
    public event Action<InputEvent>? WindowInput;
    public bool HideOnCheckableItemSelection {get;set;}=true;
    public void SetInputAsHandled()=>GetViewport()?.SetInputAsHandled();
    public void AddCheckItem(string caption,int id=-1){AddItem(caption,id);_checkable.Add(ItemCount-1);}
    public bool IsItemChecked(int i)=>_checked.Contains(i);
    public bool IsItemCheckable(int i)=>_checkable.Contains(i);
    public void SetItemAsRadioCheckable(int index,bool enabled)
    {
        if(index<0||index>=ItemCount||IsItemSeparator(index))return;
        if(enabled){_radio.Add(index);_checkable.Add(index);}
        else{_radio.Remove(index);_checkable.Remove(index);_checked.Remove(index);}
        QueueRedraw();
    }
    public void SetFocusedItem(int index)
    {
        _requestedFocus=index;
        if(IsPopupVisible){
            DeselectAll();
            if(index>=0&&index<ItemCount&&IsItemSelectable(index)&&!IsItemDisabled(index))
            {Select(index);EnsureCurrentIsVisible();}
        }
    }
    public bool IsItemSeparator(int i)=>_separators.Contains(i);
    protected override bool UseItemTextAsTooltip=>false;
    protected override bool HasVariableRows=>_separators.Count!=0;
    protected override float ItemRowHeight(int index,float standard)
    {
        if(!IsItemSeparator(index)||GetItemText(index).Length!=0)return standard;
        float height=FindStyleBox("separator")?.GetMinimumSize().Y??1;
        return MathF.Max(1,MathF.Ceiling(height)+(FindThemeConstant("v_separation")??4));
    }
    public void SetItemChecked(int i,bool value)
    {
        if(!_checkable.Contains(i))return;
        if(value)_checked.Add(i);else _checked.Remove(i);
        QueueRedraw();
    }
    public bool IsPopupVisible=>_overlay is not null;
    public override bool Visible
    {
        get=>base.Visible;
        set
        {
            if(!value&&_overlay is not null){ClosePopup();return;}
            if(!value||_overlay is not null)base.Visible=value;
        }
    }
    public PopupMenu()
    {
        base.Visible=false;
        AllowReselect=true;
        TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis;
        ItemActivated+=index=>Activate((int)index);
    }
    public void AddItem(string text,int id=-1)=>AddMenuItem(text,null,id);
    public void AddIconItem(Texture2D texture,string text,int id=-1)=>AddMenuItem(text,texture,id);
    private void AddMenuItem(string text,Texture2D? texture,int id)
    {
        int index=base.AddItem(text,texture);
        _ids.Add(id<0?index:id);
    }
    private Texture2D? CheckIcon(int index)
    {
        string key=(_radio.Contains(index)?"radio_":"")+(IsItemChecked(index)?"checked":"unchecked");
        return (IsItemDisabled(index)?FindThemeIcon(key+"_disabled"):null)??FindThemeIcon(key);
    }
    protected override float LeadingItemInset(int index)
    {
        if(_checkable.Count==0||IsItemSeparator(index))return 0;
        float width=0;
        foreach(var key in CheckIconNames)
            if(FindThemeIcon(key) is {} icon)width=MathF.Max(width,icon.GetWidth());
        return width>0?width+Math.Max(0,FindThemeConstant("h_separation")??4):0;
    }
    private static readonly string[] CheckIconNames=["checked","unchecked","checked_disabled","unchecked_disabled","radio_checked","radio_unchecked","radio_checked_disabled","radio_unchecked_disabled"];
    protected override (float Start,float End) ItemHorizontalInsets
    {
        get
        {
            return (PanelMargin(Side.Left)+(FindThemeConstant("item_start_padding")??2),
                PanelMargin(Side.Right)+(FindThemeConstant("item_end_padding")??2));
        }
    }
    protected override float ItemIconGap=>Math.Max(0,FindThemeConstant("h_separation")??4);
    internal float ContentMinimumWidth
    {
        get
        {
            var font=FindThemeFont();
            float width=0;
            int point=GetThemeFontSize("font_size");
            float rowHeight=RowHeight,iconGap=ItemIconGap;
            for(int i=0;i<ItemCount;i++)
            {
                string label=GetItemText(i).Replace('\n',' ').Replace('\r',' ');
                float text=font?.GetStringSize(label,fontSize:point).X??0;
                var icon=GetItemIcon(i);
                width=MathF.Max(width,LeadingItemInset(i)+text+(icon is not null&&icon.GetWidth()>0&&icon.GetHeight()>0?MeasureItemIcon(icon,rowHeight).X+iconGap:0));
            }
            var (start,end)=ItemHorizontalInsets;
            return width+start+end;
        }
    }
    public void AddSeparator(string label="",int id=-1)
    {
        _separators.Add(ItemCount);
        int index=base.AddItem(label,null,false);
        _ids.Add(id<0?index:id);
    }
    public new void Clear(){base.Clear();_ids.Clear();_separators.Clear();_checkable.Clear();_checked.Clear();_radio.Clear();_requestedFocus=-1;}
    // PopupMenu uses its current keyboard or mouse focus as the highlighted row.
    protected override StyleBox? ItemHighlight(bool selected,bool hovered)=>selected?FindStyleBox("hover"):null;
    protected override Color ItemTextColor(bool disabled,bool selected,bool hovered)=>disabled?
        base.ItemTextColor(true,false,false):
        (selected?FindThemeColor("font_hover_color"):null)??GetThemeColor("font_color");
    internal override void DrawBuiltIn()
    {
        base.DrawBuiltIn();
        float start=ItemHorizontalInsets.Start;
        foreach(int index in _checkable)
        {
            var row=GetItemRect(index);
            float x=row.End.X-11,y=row.GetCenter().Y-(float)GetVScrollBar().Value;
            if(y<6||y>=Size.Y-6)continue;
            if(CheckIcon(index) is {} styled)
            {
                var size=styled.GetSize();
                if(size.Y>row.Size.Y&&size.Y>0)size*=row.Size.Y/size.Y;
                DrawTextureRect(styled,new(start,y-size.Y/2,size.X,size.Y),false);
            }
            else
            {
                DrawRect(new(x,y-4,8,8),new(.55f,.62f,.7f),false,1);
                if(_checked.Contains(index))DrawRect(new(x+2,y-2,4,4),Colors.White);
            }
        }
        foreach(int index in _separators)
        {
            var row=GetItemRect(index);
            float y=row.GetCenter().Y-(float)GetVScrollBar().Value;
            if(y<2||y>=Size.Y-2)continue;
            if(GetItemText(index).Length==0&&FindStyleBox("separator") is {} styled)
            {
                float height=Math.Clamp(styled.GetMinimumSize().Y,0,row.Size.Y);
                DrawStyleBox(styled,new(row.Position.X,y-height/2,row.Size.X,height));
            }
            else DrawRect(new(5,y,Math.Max(0,Size.X-10),1),new Color(.37f,.4f,.45f));
        }
    }
    public new void RemoveItem(int index)
    {
        if(index<0||index>=_ids.Count)return;
        _separators.Remove(index);
        for(int i=0;i<_separators.Count;i++)if(_separators[i]>index)_separators[i]--;
        base.RemoveItem(index);_ids.RemoveAt(index);
        static void Shift(HashSet<int> set,int index)
        {
            var old=set.Where(n=>n!=index).Select(n=>n>index?n-1:n).ToArray();
            set.Clear();set.UnionWith(old);
        }
        Shift(_checkable,index);Shift(_checked,index);Shift(_radio,index);
        if(_requestedFocus>=index)_requestedFocus=_requestedFocus==index?-1:_requestedFocus-1;
    }
    public int GetItemId(int index)=>_ids[index];
    public void SetItemId(int index,int id)=>_ids[index]=id;
    public int GetItemIndex(int id)=>_ids.IndexOf(id);

    internal bool Open(Control owner,int current,bool mouse,bool openingPress=false)
    {
        if(owner.GetTree() is not {} tree||owner.GetViewport() is not {} viewport||IsPopupVisible||Parent is not null)return false;
        AboutToPopup?.Invoke();
        if(ItemCount==0||owner.GetTree()!=tree)return false;
        tree.ActivePopup?.ClosePopup(false);
        if(tree.ActivePopup is not null||owner.GetTree()!=tree)return false;
        tree.ActivePopup=this;_anchor=owner;_previousThemeParent=ThemeParent;ThemeParent=owner;
        var anchor=owner.GetGlobalRect();
        var viewportSize=viewport.GetVisibleRect().Size;
        float width=MathF.Min(viewportSize.X,MathF.Max(ContentMinimumWidth,anchor.Size.X));
        float height=MathF.Min(MathF.Max(24,viewportSize.Y-8),ItemCount*26+8);
        var parent=new CanvasLayer { Layer=10_000 };
        _overlay=parent;
        viewport.AddChild(parent);
        float x=Math.Clamp(anchor.Position.X,0,MathF.Max(0,viewportSize.X-width));
        float y=anchor.End.Y+height<=viewportSize.Y?anchor.End.Y:MathF.Max(0,anchor.Position.Y-height);
        Position=new(x,y);Size=new(width,height);
        parent.AddChild(this);
        // Font metrics are available only once the popup enters the tree.
        height=MathF.Min(MathF.Max(24,viewportSize.Y-8),ContentHeight);
        Size=new(width,height);
        Position=new(x,anchor.End.Y+height<=viewportSize.Y?anchor.End.Y:MathF.Max(0,anchor.Position.Y-height));
        bool focusItem=!mouse||_requestedFocus>=0;
        if(_requestedFocus>=0){current=_requestedFocus;_requestedFocus=-1;}
        if(current<0||current>=ItemCount||IsItemDisabled(current)||!IsItemSelectable(current))
            current=Enumerable.Range(0,ItemCount).FirstOrDefault(i=>!IsItemDisabled(i)&&IsItemSelectable(i),-1);
        DeselectAll();
        if(mouse)ResetCursor();
        if(current>=0)
        {
            Select(current);EnsureCurrentIsVisible();
            if(!focusItem)DeselectAll();
        }
        _openingPress=openingPress;_openedAt=Environment.TickCount64;
        if(owner.GetWindow() is { } window&&window.HasFocus())
        {
            // Godot transfers logical window focus to the embedded popup before it becomes visible.
            FocusWindow=window;
            window.NotifyFocus(false);
            if(_overlay!=parent)return false;
        }
        base.Visible=true;
        if(IsPopupVisible)GrabFocus(hideFocus:mouse);
        return IsPopupVisible;
    }
    public new void Hide()=>ClosePopup();
    internal void ClosePopup(bool restoreFocus=true,bool pointer=false)
    {
        if(_overlay is not {} parent)return;
        var owner=_anchor;
        ReleasePopupOwner();
        base.Visible=false;
        if(Parent==parent)parent.RemoveChild(this);
        parent.Free();
        if(restoreFocus&&owner?.IsInsideTree()==true&&owner.IsVisibleInTree())owner.GrabFocus(hideFocus:pointer);
    }
    public override void _ExitTree()
    {
        if(_overlay is not {} parent)return;
        ReleasePopupOwner();
        base.Visible=false;
        if(!parent.IsQueuedForDeletion())parent.QueueFree();
    }
    private void ReleasePopupOwner()
    {
        var tree=GetTree();
        var window=FocusWindow;
        FocusWindow=null;
        if(tree?.ActivePopup==this)tree.ActivePopup=null;
        _overlay=null;
        _anchor=null;
        _openingPress=_itemPress=false;
        ThemeParent=_previousThemeParent;
        _previousThemeParent=null;
        if(tree is not null&&window?.GetTree()==tree&&window.Visible&&!window.Unfocusable)
            window.NotifyFocus(true);
    }
    private void Activate(int index,bool pointer=false)
    {
        if(index<0||index>=_ids.Count||IsItemDisabled(index)||!IsItemSelectable(index))return;
        int id=_ids[index];
        if(!_checkable.Contains(index)||HideOnCheckableItemSelection)ClosePopup(pointer:pointer);
        IndexPressed?.Invoke(index);IdPressed?.Invoke(id);
    }
    public override void _Input(InputEvent input)
    {
        if(!IsPopupVisible)return;
        WindowInput?.Invoke(input);
        if(!IsPopupVisible||GetViewport()?.IsInputHandled()==true)return;
        if(input is InputEventKey {Pressed:true,Keycode:Key.Escape})
        {SetInputAsHandled();ClosePopup();return;}
        if(input is not InputEventMouseButton b)return;
        if(b.Pressed&&!GetGlobalRect().HasPoint(b.Position))
        {SetInputAsHandled();ClosePopup(pointer:true);return;}
        if(b.ButtonIndex!=MouseButton.Left||b.Pressed||!_openingPress)return;

        // The owner still has mouse capture for the press that opened us.
        // Allow a deliberate press-drag-release, but not an immediate click-through.
        _openingPress=false;
        if(!GetGlobalRect().HasPoint(b.Position))return;
        SetInputAsHandled();
        if(Environment.TickCount64-_openedAt>=400)
            Activate(GetItemAtPosition(GetGlobalTransformWithCanvas().AffineInverse()*b.Position,true),pointer:true);
    }
    public override void _GuiInput(InputEvent input)
    {
        if(input is InputEventMouseButton {ButtonIndex:MouseButton.Left} b)
        {
            int index=GetItemAtPosition(b.Position,true);
            AcceptEvent();
            if(b.Pressed)
            {
                _openingPress=false;_itemPress=true;
                if(index>=0&&!IsItemDisabled(index)&&IsItemSelectable(index))Select(index);
            }
            else if(_itemPress)
            {
                _itemPress=false;
                Activate(index,pointer:true);
            }
            return;
        }
        if(input is InputEventMouseMotion motion)
        {
            int hit=GetItemAtPosition(motion.Position,true);
            if(hit>=0&&!IsItemDisabled(hit)&&IsItemSelectable(hit))Select(hit);
            else DeselectAll();
            return;
        }
        if(input is InputEventKey {Pressed:true,Keycode:Key.Up or Key.Down} key&&ItemCount>0)
        {
            int step=key.Keycode==Key.Up?-1:1;
            int start=CurrentItem<0?(step>0?-1:0):CurrentItem;
            for(int i=1;i<=ItemCount;i++)
            {
                int candidate=(start+step*i+ItemCount*2)%ItemCount;
                if(IsItemDisabled(candidate)||!IsItemSelectable(candidate))continue;
                Select(candidate);EnsureCurrentIsVisible();break;
            }
            AcceptEvent();return;
        }
        base._GuiInput(input);
    }
}
