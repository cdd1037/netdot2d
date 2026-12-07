namespace Godot;

/// <summary>A transient popup inside the runtime window; never relaxes input routing outside that window.</summary>
public class PopupMenu:ItemList
{
    private CanvasLayer? _overlay;
    private Control? _anchor;
    private readonly List<int> _ids=[];
    private readonly List<int> _separators=[];
    private readonly HashSet<int> _checkable=[],_checked=[];
    public event Action<long>? IdPressed,IndexPressed;
    public event Action? AboutToPopup;
    public event Action<InputEvent>? WindowInput;
    public bool HideOnCheckableItemSelection {get;set;}=true;
    public void SetInputAsHandled()=>GetViewport()?.SetInputAsHandled();
    public void AddCheckItem(string caption,int id=-1){AddItem(caption,id);_checkable.Add(ItemCount-1);}
    public bool IsItemChecked(int i)=>_checked.Contains(i);
    public void SetItemChecked(int i,bool value)
    {
        if(!_checkable.Contains(i))return;
        if(value)_checked.Add(i);else _checked.Remove(i);
        QueueRedraw();
    }
    public bool IsPopupVisible=>_overlay is not null;
    public PopupMenu()
    {
        AllowReselect=true;
        TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis;
        ItemActivated+=index=>Activate((int)index);
    }
    public void AddItem(string text,int id=-1)
    {
        int index=base.AddItem(text);
        _ids.Add(id<0?index:id);
    }
    public void AddSeparator(string label="",int id=-1)
    {
        int index=base.AddItem(label,null,false);
        _ids.Add(id<0?index:id);_separators.Add(index);
    }
    public new void Clear(){base.Clear();_ids.Clear();_separators.Clear();_checkable.Clear();_checked.Clear();}
    internal override void DrawBuiltIn()
    {
        base.DrawBuiltIn();
        foreach(int index in _checkable)
        {
            var row=GetItemRect(index);
            float x=Size.X-(GetVScrollBar().Visible?27:15),y=row.GetCenter().Y-(float)GetVScrollBar().Value;
            if(y<6||y>=Size.Y-6)continue;
            DrawRect(new(x,y-4,8,8),new(.55f,.62f,.7f),false,1);
            if(_checked.Contains(index))DrawRect(new(x+2,y-2,4,4),Colors.White);
        }
        foreach(int index in _separators)
        {
            float y=GetItemRect(index).Position.Y+GetItemRect(index).Size.Y/2-(float)GetVScrollBar().Value;
            if(y>=2&&y<Size.Y-2)DrawRect(new(5,y,Math.Max(0,Size.X-10),1),new Color(.37f,.4f,.45f));
        }
    }
    public new void RemoveItem(int index)
    {
        if(index<0||index>=_ids.Count)return;
        base.RemoveItem(index);_ids.RemoveAt(index);_separators.Remove(index);
        static void Shift(HashSet<int> set,int index)
        {
            var old=set.Where(n=>n!=index).Select(n=>n>index?n-1:n).ToArray();
            set.Clear();set.UnionWith(old);
        }
        Shift(_checkable,index);Shift(_checked,index);
        for(int i=0;i<_separators.Count;i++)if(_separators[i]>index)_separators[i]--;
    }
    public int GetItemId(int index)=>_ids[index];
    public void SetItemId(int index,int id)=>_ids[index]=id;
    public int GetItemIndex(int id)=>_ids.IndexOf(id);

    internal void Open(Control owner,int current,bool mouse)
    {
        if(owner.GetTree() is not {} tree||IsPopupVisible)return;
        AboutToPopup?.Invoke();
        if(ItemCount==0||owner.GetTree()!=tree)return;
        tree.ActivePopup?.ClosePopup(false);
        tree.ActivePopup=this;_anchor=owner;Theme=owner.NearestTheme();
        var anchor=owner.GetGlobalRect();
        float width=MathF.Min(tree.ViewportSize.X,MathF.Max(64,anchor.Size.X));
        float height=MathF.Min(MathF.Max(24,tree.ViewportSize.Y-8),ItemCount*26+8);
        var parent=new CanvasLayer { Layer=10_000 };
        _overlay=parent;
        tree.Root.AddChild(parent);
        float x=Math.Clamp(anchor.Position.X,0,MathF.Max(0,tree.ViewportSize.X-width));
        float y=anchor.End.Y+height<=tree.ViewportSize.Y?anchor.End.Y:MathF.Max(0,anchor.Position.Y-height);
        Position=new(x,y);Size=new(width,height);
        parent.AddChild(this);
        // Font metrics are available only once the popup enters the tree.
        height=MathF.Min(MathF.Max(24,tree.ViewportSize.Y-8),ContentHeight);
        Size=new(width,height);
        Position=new(x,anchor.End.Y+height<=tree.ViewportSize.Y?anchor.End.Y:MathF.Max(0,anchor.Position.Y-height));
        if(current<0||current>=ItemCount||IsItemDisabled(current)||!IsItemSelectable(current))
            current=Enumerable.Range(0,ItemCount).FirstOrDefault(i=>!IsItemDisabled(i)&&IsItemSelectable(i),-1);
        DeselectAll();if(current>=0){Select(current);EnsureCurrentIsVisible();}
        if(mouse)ResetCursor();
        GrabFocus();
    }
    internal void ClosePopup(bool restoreFocus=true)
    {
        if(_overlay is not {} parent)return;
        var owner=_anchor;var tree=GetTree();
        _overlay=null;_anchor=null;
        if(tree?.ActivePopup==this)tree.ActivePopup=null;
        parent.RemoveChild(this);
        parent.Free();Theme=null;
        if(restoreFocus&&owner?.IsInsideTree()==true&&owner.IsVisibleInTree())owner.GrabFocus();
    }
    private void Activate(int index)
    {
        if(index<0||index>=_ids.Count||IsItemDisabled(index)||!IsItemSelectable(index))return;
        int id=_ids[index];
        if(!_checkable.Contains(index)||HideOnCheckableItemSelection)ClosePopup();
        IndexPressed?.Invoke(index);IdPressed?.Invoke(id);
    }
    public override void _Input(InputEvent input)
    {
        if(!IsPopupVisible)return;
        WindowInput?.Invoke(input);
        if(!IsPopupVisible||GetViewport()?.IsInputHandled()==true)return;
        if(input is InputEventKey {Pressed:true,Keycode:Key.Escape}||
           input is InputEventMouseButton {Pressed:true} b&&!GetGlobalRect().HasPoint(b.Position))
        {GetViewport()?.SetInputAsHandled();ClosePopup();}
    }
    public override void _GuiInput(InputEvent input)
    {
        if(input is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} b)
        {
            int index=GetItemAtPosition(b.Position,true);
            AcceptEvent();
            Activate(index);
            return;
        }
        if(input is InputEventMouseMotion motion)
        {
            int hit=GetItemAtPosition(motion.Position,true);
            if(hit>=0&&!IsItemDisabled(hit)&&IsItemSelectable(hit))Select(hit);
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
