namespace Godot;

public sealed class TreeItem:GodotObject
{
    public enum TreeCellMode { String,Check,Range,Icon,Custom }
    internal sealed class Cell
    {
        public string Text="",Tooltip="";
        public Variant Metadata;
        public Color? Tint,Background;
        public Font? Font;
        public Texture2D? Icon;
        public Rect2 IconRegion;
        public int FontSize,IconMaxWidth;
        public bool BackgroundOutline,ExpandRight;
        public TextServer.OverrunBehavior Overrun;
        public TreeCellMode Mode;
        public Callable Draw;
        public HorizontalAlignment Align;
        public bool Selectable=true;
    }
    private readonly Dictionary<int,Cell> _cells=[];
    private readonly List<TreeItem> _children=[];
    private bool _collapsed,_visible=true;
    private readonly int _generation;
    internal Tree Owner {get;}
    private TreeItem? Parent {get;}
    internal int SiblingIndex {get;private set;}
    internal TreeItem(Tree owner,TreeItem? parent,int generation)
        {Owner=owner;Parent=parent;_generation=generation;SiblingIndex=parent?._children.Count??0;parent?._children.Add(this);}
    internal bool Current=>_generation==Owner.Generation&&!Owner.IsFreed;
    internal IReadOnlyList<TreeItem> Children=>_children;
    internal Cell? GetCell(int column)=>_cells.GetValueOrDefault(column);
    private Cell At(int column)
    {
        if((uint)column>=(uint)Owner.Columns)throw new ArgumentOutOfRangeException(nameof(column));
        if(!Current)throw new InvalidOperationException("tree item was cleared");
        if(!_cells.TryGetValue(column,out var cell))_cells.Add(column,cell=new Cell());
        return cell;
    }
    public bool Collapsed {get=>_collapsed;set{if(_collapsed!=value){_collapsed=value;Owner.ItemVisibilityChanged();}}}
    public bool Visible {get=>_visible;set{if(_visible!=value){_visible=value;Owner.ItemVisibilityChanged();}}}
    public int CustomMinimumHeight
    {
        get=>_minimumHeight;
        set{int height=Math.Max(0,value);if(_minimumHeight!=height){_minimumHeight=height;Owner.ItemGeometryChanged();}}
    }
    private int _minimumHeight;
    public Tree GetTree()=>Owner;
    public TreeItem CreateChild(int index=-1)=>Owner.CreateItem(this,index);
    public int GetIndex()=>SiblingIndex;
    public void MoveBefore(TreeItem item)
    {
        if(item==this)return;
        if(!Current||!item.Current||Parent is not {} parent||item.Parent!=parent)
            throw new ArgumentException("expected a sibling in the same tree",nameof(item));
        var siblings=parent._children;
        siblings.RemoveAt(SiblingIndex);
        siblings.Insert(siblings.IndexOf(item),this);
        for(int i=0;i<siblings.Count;i++)siblings[i].SiblingIndex=i;
        Owner.ItemVisibilityChanged();
    }
    public TreeItem? GetParent()=>Parent;
    public TreeItem[] GetChildren()=>_children.ToArray();
    public TreeItem? GetChild(int index)=>index<0||index>=_children.Count?null:_children[index];
    public TreeItem? GetFirstChild()=>GetChild(0);
    public int GetChildCount()=>_children.Count;
    public void SetText(int column,string text){At(column).Text=text;Owner.QueueRedraw();}
    public string GetText(int column)=>GetCell(column)?.Text??"";
    public void SetTooltipText(int column,string tooltip)=>At(column).Tooltip=tooltip;
    public string GetTooltipText(int column)=>GetCell(column)?.Tooltip??"";
    public void SetMetadata(int column,Variant metadata)=>At(column).Metadata=metadata;
    public Variant GetMetadata(int column)=>GetCell(column)?.Metadata??default;
    public void SetSelectable(int column,bool selectable)
    {
        bool clear=!selectable&&Owner.SelectMode!=Tree.SelectModeEnum.Multi&&IsSelected(column);
        At(column).Selectable=selectable;
        if(clear)Owner.DeselectAll();else Owner.QueueRedraw();
    }
    public bool IsSelectable(int column)=>column>=0&&column<Owner.Columns&&GetCell(column)?.Selectable!=false;
    public void SetTextAlignment(int column,HorizontalAlignment align){At(column).Align=align;Owner.QueueRedraw();}
    public HorizontalAlignment GetTextAlignment(int column)=>GetCell(column)?.Align??HorizontalAlignment.Left;
    public Color GetCustomColor(int column)=>GetCell(column)?.Tint??default;
    public void SetCustomBgColor(int column,Color color,bool justOutline=false)
    {var cell=At(column);cell.Background=color;cell.BackgroundOutline=justOutline;Owner.QueueRedraw();}
    public void ClearCustomBgColor(int column){At(column).Background=null;Owner.QueueRedraw();}
    public void SetCustomFont(int column,Font? font){At(column).Font=font;Owner.QueueRedraw();}
    public Font? GetCustomFont(int column)=>GetCell(column)?.Font;
    public void SetCustomFontSize(int column,int fontSize){At(column).FontSize=fontSize;Owner.QueueRedraw();}
    public int GetCustomFontSize(int column)=>GetCell(column)?.FontSize??-1;
    public void SetIcon(int column,Texture2D? icon){At(column).Icon=icon;Owner.QueueRedraw();}
    public Texture2D? GetIcon(int column)=>GetCell(column)?.Icon;
    public void SetIconRegion(int column,Rect2 region){At(column).IconRegion=region;Owner.QueueRedraw();}
    public Rect2 GetIconRegion(int column)=>GetCell(column)?.IconRegion??default;
    public void SetIconMaxWidth(int column,int maxWidth){At(column).IconMaxWidth=maxWidth;Owner.QueueRedraw();}
    public int GetIconMaxWidth(int column)=>GetCell(column)?.IconMaxWidth??0;
    public void SetExpandRight(int column,bool value){At(column).ExpandRight=value;Owner.QueueRedraw();}
    public void SetTextOverrunBehavior(int column,TextServer.OverrunBehavior behavior)
    {At(column).Overrun=behavior;Owner.QueueRedraw();}
    public TextServer.OverrunBehavior GetTextOverrunBehavior(int column)=>GetCell(column)?.Overrun??default;
    public void SetCellMode(int column,TreeCellMode mode){At(column).Mode=mode;Owner.QueueRedraw();}
    public void SetCustomDrawCallback(int column,Callable callback){At(column).Draw=callback;Owner.QueueRedraw();}
    public void SetCustomColor(int column,Color color){At(column).Tint=color;Owner.QueueRedraw();}
    public void ClearCustomColor(int column){At(column).Tint=null;Owner.QueueRedraw();}
    public void Select(int column)=>Select(column,true);
    public void Select(int column,bool setAsCursor)=>Owner.SelectCell(this,column,setAsCursor);
    public void Deselect(int column)=>Owner.DeselectCell(this,column);
    public bool IsSelected(int column)=>Owner.IsCellSelected(this,column);
    internal bool IsAnyColumnSelected()=>Enumerable.Range(0,Owner.Columns).Any(IsSelected);

}

public class Tree:Control
{
    internal override bool ClipsBuiltInDrawing=>true;
    public enum SelectModeEnum { Single,Row,Multi }
    private sealed class Column
    {
        public string Title="";
        public HorizontalAlignment Align=HorizontalAlignment.Left;
        public float Ratio=1;
        public int Minimum=24;
        public bool Expand=true;
    }
    private record struct Row(TreeItem Item,int Depth);
    private readonly Dictionary<int,Column> _columns=[];
    private int _columnCount=1,_selectedColumn=-1;
    private bool _hideRoot,_titles;
    private SelectModeEnum _mode;
    // In Multi the cursor and selected cells are independent.
    private TreeItem? _root,_selected,_shiftAnchor,_deferredSelection;
    private int _deferredColumn;
    private readonly HashSet<(TreeItem Item,int Column)> _multiSelection=[];
    private List<Row>? _rows;
    private Geometry? _geometry;
    private Vector2 _geometrySize;
    private long _layoutStamp,_geometryThemeStamp;
    private Font? _geometryCaptionFont,_geometryProjectFont;
    private float _scrollX,_scrollY;
    private int _dragAxis;
    private float _dragAt,_dragValue;
    internal int Generation {get;private set;}
    public Tree()
    {
        FocusMode=FocusModeEnum.All;
        FocusEntered+=QueueRedraw;FocusExited+=()=>{_dragAxis=0;_shiftAnchor=_deferredSelection=null;QueueRedraw();};
        VisibilityChanged+=()=>{if(!IsVisibleInTree())_dragAxis=0;};
    }
    public int Columns
    {
        get=>_columnCount;
        set
        {
            if(value is <1 or >512)throw new ArgumentOutOfRangeException(nameof(value));
            if(_columnCount!=value){_columnCount=value;_multiSelection.RemoveWhere(c=>c.Column>=value);
                if(_selectedColumn>=value){_selected=null;_selectedColumn=-1;}InvalidateLayout();ItemGeometryChanged();}
        }
    }
    public bool HideRoot {get=>_hideRoot;set{if(_hideRoot!=value){_hideRoot=value;ItemVisibilityChanged();}}}
    public bool ColumnTitlesVisible {get=>_titles;set{if(_titles!=value){_titles=value;InvalidateLayout();ItemGeometryChanged();}}}
    public SelectModeEnum SelectMode
    {
        get=>_mode;
        set
        {
            if(_mode==value)return;
            if(value==SelectModeEnum.Multi&&_selected is {} item)
                for(int i=0;i<Columns;i++)if(IsCellSelected(item,i))_multiSelection.Add((item,i));
            if(value!=SelectModeEnum.Multi)_multiSelection.Clear();
            _shiftAnchor=_deferredSelection=null;
            _mode=value;QueueRedraw();
        }
    }
    public bool AllowRmbSelect {get;set;}
    public bool AutoTooltip {get;set;}=true;
    public bool HideFolding {get=>_hideFolding;set{_hideFolding=value;QueueRedraw();}}
    public bool ScrollHorizontalEnabled {get=>_horizontal;set{if(_horizontal!=value){_horizontal=value;ItemGeometryChanged();}}}
    private bool _hideFolding,_horizontal=true;
    public event Action<long,long>? ColumnTitleClicked;
    public event Action? ItemSelected,CellSelected,ItemActivated,NothingSelected;
    public event Action<TreeItem>? ItemCollapsed;
    public event Action<TreeItem,long,bool>? MultiSelected;
    private Column At(int index)
    {
        if((uint)index>=(uint)Columns)throw new ArgumentOutOfRangeException(nameof(index));
        if(!_columns.TryGetValue(index,out var c))_columns.Add(index,c=new Column());
        return c;
    }
    public void SetColumnTitle(int column,string title){At(column).Title=title;QueueRedraw();}
    public string GetColumnTitle(int column)=>At(column).Title;
    public void SetColumnTitleAlignment(int column,HorizontalAlignment alignment){At(column).Align=alignment;QueueRedraw();}
    public void SetColumnExpandRatio(int column,int ratio){At(column).Ratio=Math.Max(1,ratio);ItemGeometryChanged();}
    public void SetColumnExpand(int column,bool expand){At(column).Expand=expand;ItemGeometryChanged();}
    public void SetColumnCustomMinimumWidth(int column,int width){At(column).Minimum=Math.Max(0,width);ItemGeometryChanged();}
    internal void ItemVisibilityChanged(){_rows=null;ItemGeometryChanged();}
    internal void ItemGeometryChanged(){_geometry=null;QueueRedraw();}
    public TreeItem CreateItem(TreeItem? parent=null,int index=-1)
    {
        if(index!=-1)throw new NotSupportedException("insert-index TreeItem creation");
        parent??=_root;
        if(parent is not null&&(parent.Owner!=this||!parent.Current))throw new ArgumentException("parent is not in this tree",nameof(parent));
        var item=new TreeItem(this,parent,Generation);
        _root??=item;ItemVisibilityChanged();return item;
    }
    public TreeItem? GetRoot()=>_root;
    public void Clear()
    {
        Generation++;_root=null;_scrollY=_scrollX=0;DeselectAll();ItemVisibilityChanged();
    }
    public TreeItem? GetSelected()=>_selected;
    public int GetSelectedColumn()=>_selectedColumn;
    public TreeItem? GetNextSelected(TreeItem? from)
    {
        if(from is not null&&!Owns(from))return null;
        for(var next=from is null?_root:NextItem(from);next is not null;next=NextItem(next))
        {
            if(_mode==SelectModeEnum.Multi
                ? Enumerable.Range(0,Columns).Any(c=>_multiSelection.Contains((next,c)))
                : next.IsAnyColumnSelected())return next;
        }
        return null;
    }
    private static TreeItem? NextItem(TreeItem item)
    {
        if(item.GetFirstChild() is {} child)return child;
        while(item.GetParent() is {} parent)
        {
            var siblings=parent.Children;
            if(item.SiblingIndex+1<siblings.Count)return siblings[item.SiblingIndex+1];
            item=parent;
        }
        return null;
    }
    public void DeselectAll()
    {
        _multiSelection.Clear();_selected=_shiftAnchor=_deferredSelection=null;_selectedColumn=-1;QueueRedraw();
    }
    private bool Owns(TreeItem item)=>item.Current&&item.Owner==this;
    internal bool IsCellSelected(TreeItem item,int column)=>Owns(item)&&item.IsSelectable(column)&&
        (_mode==SelectModeEnum.Multi?_multiSelection.Contains((item,column)):
        _selected==item&&(_mode==SelectModeEnum.Row||_selectedColumn==column));
    private void SetCursor(TreeItem item,int column)
    {
        if(_mode!=SelectModeEnum.Multi||!Owns(item)||(uint)column>=(uint)Columns)return;
        _selected=item;_selectedColumn=column;QueueRedraw();
    }
    internal void DeselectCell(TreeItem item,int column)
    {
        if(!Owns(item)||(uint)column>=(uint)Columns)return;
        if(_mode==SelectModeEnum.Multi)
        {_multiSelection.Remove((item,column));SetCursor(item,column);}
        else if(_selected==item&&(_mode==SelectModeEnum.Row||_selectedColumn==column))DeselectAll();
    }
    public void SetSelected(TreeItem item,int column)
    {
        if(_mode!=SelectModeEnum.Multi)SelectCell(item,column);
        else if(Owns(item)&&item.IsSelectable(column))MultiSelectOnly(item,column);
    }
    internal void SelectCell(TreeItem item,int column,bool setAsCursor=true)
    {
        if(!Owns(item)||!item.IsSelectable(column))return;
        if(_mode==SelectModeEnum.Multi)
        {
            _multiSelection.Add((item,column));
            if(setAsCursor)SetCursor(item,column);else QueueRedraw();
            return;
        }
        if(_selected==item&&(_mode==SelectModeEnum.Row||_selectedColumn==column))return;
        _selected=item;_selectedColumn=column;QueueRedraw();
        if(_mode==SelectModeEnum.Row)ItemSelected?.Invoke();else CellSelected?.Invoke();
    }
    private void ChangeMultiSelection(TreeItem item,int column,bool selected)
    {
        bool changed=selected?_multiSelection.Add((item,column)):_multiSelection.Remove((item,column));
        if(changed)MultiSelected?.Invoke(item,column,selected);
    }
    private void MultiSelectOnly(TreeItem item,int column)
    {
        // Godot emits cell/multi events in depth-first cell order for exclusive selection.
        for(var node=_root;node is not null;node=NextItem(node))
        {
            if(!node.Visible||!AncestorsVisible(node))continue;
            for(int c=0;c<Columns;c++)
            {
                if(!node.IsSelectable(c))continue;
                if(node==item&&c==column)
                {
                    bool changed=!_multiSelection.Contains((item,column));
                    if(changed)_multiSelection.Add((item,column));
                    if(changed||_selected!=item||_selectedColumn!=column)
                    {SetCursor(item,column);CellSelected?.Invoke();}
                    if(changed)MultiSelected?.Invoke(item,column,true);
                }
                else ChangeMultiSelection(node,c,false);
            }
        }
        QueueRedraw();
    }
    private static bool AncestorsVisible(TreeItem item)
    {
        for(var p=item.GetParent();p is not null;p=p.GetParent())if(!p.Visible)return false;
        return true;
    }
    private void MoveMultiCursor(TreeItem item,int column)
    {
        _selected=item;_selectedColumn=column;
        ScrollToItem(item);CellSelected?.Invoke();QueueRedraw();
    }
    private static bool Command(InputEventWithModifiers input)=>OperatingSystem.IsMacOS()?input.MetaPressed:input.CtrlPressed;
    private List<Row> Rows()
    {
        if(_rows is {} existing)return existing;
        List<Row> rows=[];
        if(_root is not {} r)return _rows=rows;
        var pending=new Stack<Row>();pending.Push(new(r,_hideRoot?-1:0));
        while(pending.TryPop(out var row))
        {
            if(!row.Item.Visible)continue;
            if(row.Depth>=0)rows.Add(row);
            if(row.Depth<0||!row.Item.Collapsed)
                for(int i=row.Item.Children.Count-1;i>=0;i--)pending.Push(new(row.Item.Children[i],row.Depth+1));
        }
        return _rows=rows;
    }
    private int FontSize=>Math.Clamp(GetThemeFontSize("font_size"),6,128);
    private float RowHeight=>Math.Max(18,MathF.Ceiling(FindThemeFont()?.GetHeight(FontSize)??FontSize)+Math.Max(0,FindThemeConstant("v_separation")??4));
    private float Header=>_titles?RowHeight+2:0;
    private const float Rail=10,Indent=16;
    private readonly record struct Geometry(float[] Widths,float[] RowOffsets,float Step,float Header,float BodyWidth,float BodyHeight,float MaxX,float MaxY);
    private Geometry Measure()
    {
        var projectFont=Tree?.ProjectFont??SceneTree.Active?.ProjectFont;
        if(_geometry is {} cached&&_geometrySize==Size&&_layoutStamp==LayoutRevision&&
            _geometryThemeStamp==Godot.Theme.VisualRevision&&_geometryCaptionFont==CaptionFont&&_geometryProjectFont==projectFont)
            return cached;
        _geometrySize=Size;_layoutStamp=LayoutRevision;_geometryThemeStamp=Godot.Theme.VisualRevision;
        _geometryCaptionFont=CaptionFont;_geometryProjectFont=projectFont;
        float step=RowHeight,header=_titles?step+2:0;
        float width=MathF.Max(0,Size.X),height=Math.Max(0,Size.Y-header);
        var items=Rows();
        var offsets=new float[items.Count+1];
        for(int i=0;i<items.Count;i++)offsets[i+1]=offsets[i]+Math.Max(step,items[i].Item.CustomMinimumHeight);
        float rows=offsets[^1];
        var widths=new float[Columns];float min=0,total=0;
        for(int i=0;i<widths.Length;i++){var col=At(i);widths[i]=col.Minimum;min+=widths[i];if(col.Expand)total+=col.Ratio;}
        // Scrollbars can make the other axis overflow.
        bool sy=rows>height,sx=_horizontal&&min>width-(sy?Rail:0);sy|=rows>height-(sx?Rail:0);
        sx|=_horizontal&&min>width-(sy?Rail:0);
        float bodyW=MathF.Max(0,width-(sy?Rail:0)),bodyH=MathF.Max(0,height-(sx?Rail:0));
        float extra=MathF.Max(0,bodyW-min);int last=widths.Length-1;
        for(int i=0;i<widths.Length;i++)
        {
            var c=At(i);
            if(total>0&&c.Expand)widths[i]+=extra*c.Ratio/total;
            else if(total==0&&i==last)widths[i]+=extra;
        }
        float maxX=sx?MathF.Max(0,min-bodyW):0,maxY=MathF.Max(0,rows-bodyH);
        _scrollX=Math.Clamp(_scrollX,0,maxX);_scrollY=Math.Clamp(_scrollY,0,maxY);
        var measured=new Geometry(widths,offsets,step,header,bodyW,bodyH,maxX,maxY);
        _geometry=measured;return measured;
    }
    public int GetColumnWidth(int column)=>(int)Measure().Widths[column];
    public Vector2 GetScroll(){Measure();return new(_scrollX,_scrollY);}
    public Rid GetCustomDrawingCanvasItem()=>GetCanvasItem();
    public TreeItem? GetItemAtPosition(Vector2 position)
    {
        var g=Measure();int row=RowAtPoint(g,position);
        return row>=0&&ColAt(g,position.X+_scrollX)>=0?Rows()[row].Item:null;
    }
    public override string _GetTooltip(Vector2 atPosition)
    {
        var g=Measure();int row=RowAtPoint(g,atPosition),column=ColAt(g,atPosition.X+_scrollX);
        if(row<0||column<0||Rows()[row].Item.GetCell(column) is not {} cell)return base._GetTooltip(atPosition);
        if(cell.Tooltip.Length>0)return cell.Tooltip;
        if(AutoTooltip&&(cell.Font??FindThemeFont()) is {} font&&cell.Text.Length is >0 and <=2048&&
            font.GetStringSize(cell.Text,fontSize:cell.FontSize>0?cell.FontSize:FontSize).X>g.Widths[column]-10)
            return cell.Text;
        return base._GetTooltip(atPosition);
    }
    private int RowAtPoint(Geometry g,Vector2 p)=>p.X<0||p.X>=g.BodyWidth||p.Y<g.Header||p.Y>=g.Header+g.BodyHeight?
        -1:RowAtOffset(g,p.Y-g.Header+_scrollY);
    private static int RowAtOffset(Geometry g,float y)
    {
        int i=Array.BinarySearch(g.RowOffsets,y);
        if(i<0)i=~i-1;
        return i>=0&&i<g.RowOffsets.Length-1?i:-1;
    }
    public Rect2 GetItemAreaRect(TreeItem item,int column=-1,int buttonIndex=-1)
    {
        var g=Measure();int row=Rows().FindIndex(p=>p.Item==item);
        if(row<0||column>=Columns)return default;
        float x=-_scrollX,width=g.Widths.Sum();
        if(column>=0){for(int i=0;i<column;i++)x+=g.Widths[i];width=g.Widths[column];}
        return new(x,g.Header+g.RowOffsets[row]-_scrollY,width,g.RowOffsets[row+1]-g.RowOffsets[row]);
    }
    public void ScrollToItem(TreeItem item,bool centerOnItem=false)
    {
        int row=Rows().FindIndex(p=>p.Item==item);
        if(row<0)return;
        var g=Measure();float y=g.RowOffsets[row],end=g.RowOffsets[row+1];
        _scrollY=Math.Clamp(centerOnItem?(y+end-g.BodyHeight)/2:
            y<_scrollY?y:end>_scrollY+g.BodyHeight?end-g.BodyHeight:_scrollY,0,g.MaxY);
        QueueRedraw();
    }
    private static int ColAt(Geometry g,float x)
    {
        if(x<0)return -1;
        for(int i=0;i<g.Widths.Length;i++){if(x<g.Widths[i])return i;x-=g.Widths[i];}
        return -1;
    }
    private void Toggle(TreeItem item)
    {
        if(item.GetChildCount()==0)return;
        item.Collapsed=!item.Collapsed;ItemCollapsed?.Invoke(item);
    }
    private static float Thumb(float track,float viewport,float max)=>Math.Clamp(max<=0?track:track*viewport/(viewport+max),MathF.Min(10,track),track);
    public override void _GuiInput(InputEvent input)
    {
        var g=Measure();
        if(input is InputEventKey {Pressed:false,Keycode:Key.Shift})_shiftAnchor=null;
        if(input is InputEventMouseMotion mm&&_dragAxis!=0)
        {
            if((mm.ButtonMask&MouseButtonMask.Left)==0){_dragAxis=0;return;}
            float delta=_dragAxis==1?mm.Position.Y-_dragAt:mm.Position.X-_dragAt;
            Drag(g,delta);AcceptEvent();return;
        }
        if(input is InputEventMouseButton b)
        {
            if(!b.Pressed)
            {
                if(b.ButtonIndex==MouseButton.Left)
                {
                    if(_dragAxis!=0){_dragAxis=0;AcceptEvent();}
                    if(_deferredSelection is {} deferred)
                    {_deferredSelection=null;SetSelected(deferred,_deferredColumn);AcceptEvent();}
                }
                return;
            }
            if(b.ButtonIndex is MouseButton.WheelDown or MouseButton.WheelUp)
            {
                float old=_scrollY;
                _scrollY=Math.Clamp(_scrollY+(b.ButtonIndex==MouseButton.WheelDown?1:-1)*3*g.Step*(float)b.Factor,0,g.MaxY);
                if(_scrollY!=old){QueueRedraw();AcceptEvent();}return;
            }
            if(b.ButtonIndex is not (MouseButton.Left or MouseButton.Right))return;
            var p=b.Position;
            if(p.Y>=0&&p.Y<g.Header&&p.X>=0&&p.X<g.BodyWidth)
            {
                int column=ColAt(g,p.X+_scrollX);
                if(column>=0){ColumnTitleClicked?.Invoke(column,(long)b.ButtonIndex);AcceptEvent();}
                return;
            }
            if(b.ButtonIndex==MouseButton.Right)
            {
                int index=RowAtPoint(g,p),column=ColAt(g,p.X+_scrollX);
                if(AllowRmbSelect&&index>=0&&column>=0)
                {SelectCell(Rows()[index].Item,column);AcceptEvent();}
                return;
            }
            if(g.MaxY>0&&p.X>=g.BodyWidth&&p.Y>=g.Header&&p.Y<g.Header+g.BodyHeight)
            {StartDrag(g,1,p.Y-g.Header);AcceptEvent();return;}
            if(g.MaxX>0&&p.Y>=g.Header+g.BodyHeight&&p.X<g.BodyWidth)
            {StartDrag(g,2,p.X);AcceptEvent();return;}
            if(p.Y<g.Header)return;
            var rows=Rows();int row=RowAtPoint(g,p),col=ColAt(g,p.X+_scrollX);
            if((uint)row>=(uint)rows.Count||col<0)
            {
                if(_mode!=SelectModeEnum.Multi){DeselectAll();NothingSelected?.Invoke();}
                else if(!b.ShiftPressed&&!Command(b))NothingSelected?.Invoke();
                return;
            }
            var item=rows[row];float x=p.X+_scrollX;
            if(!_hideFolding&&col==0&&item.Item.GetChildCount()>0&&x>=item.Depth*Indent&&x<(item.Depth+1)*Indent)
                Toggle(item.Item);
            else if(_mode==SelectModeEnum.Multi)
            {
                if(b.DoubleClick)ItemActivated?.Invoke();
                else if(item.Item.IsSelectable(col))
                {
                    if(Command(b))
                    {
                        SetCursor(item.Item,col);
                        ChangeMultiSelection(item.Item,col,!item.Item.IsSelected(col));
                    }
                    else if(b.ShiftPressed&&_selected is {} anchor&&anchor!=item.Item)
                        ClickRange(item.Item,anchor);
                    else if(item.Item.IsSelected(col)&&_multiSelection.Where(c=>c.Item.IsSelectable(c.Column)).Skip(1).Any())
                    {_deferredSelection=item.Item;_deferredColumn=col;}
                    else MultiSelectOnly(item.Item,col);
                }
            }
            else
            {
                bool same=_selected==item.Item&&(_mode==SelectModeEnum.Row||_selectedColumn==col);
                SelectCell(item.Item,col);
                if(b.DoubleClick&&same)ItemActivated?.Invoke();
            }
            AcceptEvent();return;
        }
        if(input is InputEventKey {Pressed:true} key&&EditKey(key))AcceptEvent();
    }
    private void ClickRange(TreeItem item,TreeItem anchor)
    {
        // Mouse ranges add all selectable columns in the inclusive visible row range.
        bool inRange=false;
        for(var node=_root;node is not null;node=NextItem(node))
        {
            if(!node.Visible||!AncestorsVisible(node))continue;
            bool edge=node==item||node==anchor;
            if(edge)inRange=!inRange;
            bool collapsedAncestor=false;
            for(var p=node.GetParent();p is not null;p=p.GetParent())
                if(p.Collapsed){collapsedAncestor=true;break;}
            if(inRange||edge||collapsedAncestor)
                for(int c=0;c<Columns;c++)if(node.IsSelectable(c))ChangeMultiSelection(node,c,!collapsedAncestor);
        }
        QueueRedraw();
    }
    private void StartDrag(Geometry g,int axis,float point)
    {
        _dragAxis=axis;_dragAt=axis==1?point+g.Header:point;_dragValue=axis==1?_scrollY:_scrollX;
        float length=axis==1?g.BodyHeight:g.BodyWidth,max=axis==1?g.MaxY:g.MaxX;
        float thumb=Thumb(length,length,max),position=length>thumb?_dragValue/max*(length-thumb):0;
        if(point<position||point>=position+thumb)Drag(g,point-position-thumb/2);
        _dragValue=axis==1?_scrollY:_scrollX;
    }
    private void Drag(Geometry g,float delta)
    {
        bool vertical=_dragAxis==1;
        float length=vertical?g.BodyHeight:g.BodyWidth,max=vertical?g.MaxY:g.MaxX;
        float value=Math.Clamp(_dragValue+delta*max/Math.Max(1,length-Thumb(length,length,max)),0,max);
        if(vertical)_scrollY=value;else _scrollX=value;
        QueueRedraw();
    }
    private bool EditKey(InputEventKey key)
    {
        if(key.CtrlPressed||key.AltPressed||key.MetaPressed)return false;
        if(_mode==SelectModeEnum.Multi)return EditMultiKey(key);

        var rows=Rows();if(rows.Count==0)return false;
        int row=rows.FindIndex(r=>r.Item==_selected),col=Math.Max(0,_selectedColumn);
        if(key.Keycode is Key.Enter or Key.KpEnter)
        {if(_selected is null)return false;ItemActivated?.Invoke();return true;}
        if(key.Keycode is Key.Left or Key.Right)
        {
            bool right=key.Keycode==Key.Right;
            if(row<0)return false;
            var item=rows[row].Item;
            if(_mode==SelectModeEnum.Row)
            {
                if(item.GetChildCount()>0&&item.Collapsed==right)Toggle(item);
                else if(!right&&item.GetParent() is {} parent&&rows.Any(r=>r.Item==parent))
                {SelectCell(parent,col);ScrollToItem(parent);}
            }
            else for(int c=col+(right?1:-1);c>=0&&c<Columns;c+=right?1:-1)
                if(item.IsSelectable(c)){SelectCell(item,c);break;}
            return true;
        }
        if(key.Keycode is not (Key.Up or Key.Down or Key.Home or Key.End or Key.Pageup or Key.Pagedown))return false;
        bool back=key.Keycode is Key.Up or Key.End or Key.Pageup;int step=back?-1:1;
        int jump=key.Keycode is Key.Pageup or Key.Pagedown?Math.Max(1,(int)(Size.Y/RowHeight)-1):1;
        int target=key.Keycode switch {Key.Home=>0,Key.End=>rows.Count-1,_ when row<0=>back?rows.Count-1:0,_=>Math.Clamp(row+step*jump,0,rows.Count-1)};
        for(;target>=0&&target<rows.Count;target+=step)
        {
            var item=rows[target].Item;
            if(!item.IsSelectable(col))continue;
            SelectCell(item,col);ScrollToItem(item);break;
        }
        return true;
    }

    private bool EditMultiKey(InputEventKey key)
    {
        var rows=Rows();
        if(rows.Count==0)return false;
        int row=rows.FindIndex(r=>r.Item==_selected),col=Math.Max(0,_selectedColumn);
        if(!key.ShiftPressed)_shiftAnchor=null;
        if(key.Keycode is Key.Enter or Key.KpEnter)
        {if(_selected is null)return false;ItemActivated?.Invoke();return true;}
        if(key.Keycode==Key.Space)
        {
            if(_selected is {} item&&item.IsSelectable(_selectedColumn))
                ChangeMultiSelection(item,_selectedColumn,!item.IsSelected(_selectedColumn));
            QueueRedraw();return true;
        }
        if(key.Keycode is Key.Left or Key.Right)
        {
            if(row<0)return false;
            var item=rows[row].Item;bool right=key.Keycode==Key.Right;
            if(key.ShiftPressed)
            {
                for(var node=item;node is not null;node=NextItem(node))
                {
                    bool beneath=false;
                    for(var p=node.GetParent();p is not null;p=p.GetParent())if(p==item){beneath=true;break;}
                    if(node!=item&&!beneath)break;
                    if(node.GetChildCount()>0&&node.Collapsed==right)Toggle(node);
                }
                return true;
            }
            int nextCol=col+(right?1:-1);
            if(nextCol>=0&&nextCol<Columns){MoveMultiCursor(item,nextCol);return true;}
            if(item.GetChildCount()>0&&item.Collapsed==right){Toggle(item);return true;}
            if(!right&&Columns==1)
            {
                if(item.GetParent() is {} parent&&rows.Any(r=>r.Item==parent)&&parent.IsSelectable(col))
                {MultiSelectOnly(parent,col);ScrollToItem(parent);}
                return true;
            }
            int nextRow=row+(right?1:-1);
            if(nextRow>=0&&nextRow<rows.Count)MoveMultiCursor(rows[nextRow].Item,right?0:Columns-1);
            return true;
        }
        if(key.Keycode is not (Key.Up or Key.Down or Key.Home or Key.End or Key.Pageup or Key.Pagedown))return false;
        int target=key.Keycode switch
        {
            Key.Home=>0,Key.End=>rows.Count-1,
            Key.Pageup when row>=0=>Math.Max(0,row-10),
            Key.Pagedown when row>=0=>Math.Min(rows.Count-1,row+10),
            Key.Up=>row<0?rows.Count-1:Math.Max(0,row-1),
            Key.Down=>row<0?0:Math.Min(rows.Count-1,row+1),
            _=>row
        };
        if(target<0)return true;
        if(key.ShiftPressed&&row>=0&&key.Keycode is Key.Up or Key.Down)
        {
            _shiftAnchor??=_selected;
            int anchor=rows.FindIndex(r=>r.Item==_shiftAnchor);
            if(anchor<0)anchor=row;
            for(int i=0;i<rows.Count;i++)
                if(rows[i].Item.IsSelectable(col))
                    ChangeMultiSelection(rows[i].Item,col,i>=Math.Min(anchor,target)&&i<=Math.Max(anchor,target));
            SetCursor(rows[target].Item,col);ScrollToItem(rows[target].Item);
        }
        else if(target!=row)
        {
            // Home/End can place the Godot cursor before any column is established.
            int targetColumn=key.Keycode is Key.Home or Key.End?_selectedColumn:col;
            MoveMultiCursor(rows[target].Item,targetColumn);
        }
        return true;
    }

    internal override Vector2 Intrinsic=>new(48,RowHeight+Header);
    internal override void DrawBuiltIn()
    {
        var g=Measure();var box=new Rect2(Vector2.Zero,Size);
        if(FindStyleBox("panel") is {} bg)DrawStyleBox(bg,box);else DrawRect(box,new Color(.096f,.11f,.135f));
        var font=FindThemeFont();int point=FontSize;
        if(_titles)
        {
            int headerStart=DrawCommandCount;
            DrawRect(new(0,0,g.BodyWidth,g.Header),new Color(.17f,.20f,.24f));
            float x=-_scrollX;
            for(int c=0;c<Columns;c++)
            {
                var col=At(c);
                Text(col.Title,x+5,0,g.Widths[c]-10,g.Header,col.Align,GetThemeColor("title_button_color"));
                x+=g.Widths[c];
                DrawRect(new(x-1,0,1,g.Header),new Color(.25f,.29f,.35f));
            }
            ClipDrawCommandsFrom(headerStart,new(0,0,g.BodyWidth,g.Header));
        }
        int rowsStart=DrawCommandCount;
        var rows=Rows();
        int first=Math.Max(0,RowAtOffset(g,_scrollY));
        for(int i=first;i<rows.Count;i++)
        {
            var (item,depth)=rows[i];
            float height=g.RowOffsets[i+1]-g.RowOffsets[i];
            float y=g.Header+g.RowOffsets[i]-_scrollY;if(y>=g.Header+g.BodyHeight)break;
            float x=-_scrollX;
            for(int c=0;c<Columns;c++)
            {
                float w=g.Widths[c],indent=c==0?(depth+(_hideFolding?0:1))*Indent:0;
                var cell=item.GetCell(c);
                if(cell?.Background is {} tint)DrawRect(new(x,y,w,height),tint,!cell.BackgroundOutline);
                bool selected=item.IsSelected(c);
                if(selected)
                    DrawRect(new(x,y,w,height),FindThemeColor("selection_color")??new Color(.23f,.36f,.51f));
                if(!_hideFolding&&c==0&&item.GetChildCount()>0)
                {
                    float a=x+depth*Indent+5,b=y+height/2;
                    for(int j=0;j<4;j++)
                        if(item.Collapsed)DrawRect(new(a+j,b-3+j,1,Math.Max(1,7-j*2)),Colors.White);
                        else DrawRect(new(a+j,b-2+j,Math.Max(1,7-j*2),1),Colors.White);
                }
                if(cell is not null)
                {
                    float left=x+5+indent,available=w-10-indent;
                    if(cell.ExpandRight)
                        for(int next=c+1;next<Columns&&item.GetCell(next) is not {Text.Length:>0} and not {Icon:not null};next++)
                            available+=g.Widths[next];
                    if(cell.Mode==TreeItem.TreeCellMode.Custom&&cell.Draw.TwoArguments is not null)
                        cell.Draw.Call(item,new Rect2(x+indent,y,Math.Max(0,w-indent),height));
                    if(cell.Icon is {} icon&&available>0)
                    {
                        bool region=cell.IconRegion.Size.X>0&&cell.IconRegion.Size.Y>0;
                        var source=region?cell.IconRegion:new Rect2(Vector2.Zero,icon.GetSize());
                        var size=source.Size;
                        if(size.X>0&&size.Y>0)
                        {
                            float maxWidth=cell.IconMaxWidth>0?Math.Min(available,cell.IconMaxWidth):available;
                            size*=Math.Min(1,Math.Min(maxWidth/size.X,height/size.Y));
                            DrawTextureRectRegion(icon,new(left,y+(height-size.Y)/2,size.X,size.Y),source);
                            float advance=size.X+GetThemeConstant("icon_h_separation");
                            left+=advance;available-=advance;
                        }
                    }
                    if(cell.Mode!=TreeItem.TreeCellMode.Icon)
                        Text(cell.Text,left,y,available,height,cell.Align,
                            cell.Tint??GetThemeColor(selected?"font_selected_color":"font_color"),cell.Font,cell.FontSize,cell.Overrun);
                }
                if(_mode==SelectModeEnum.Multi&&item==_selected&&c==_selectedColumn&&HasFocus())
                    DrawRect(new(x,y,w,height),FindThemeColor("font_color")??Colors.White,false,1);
                x+=w;
            }
        }
        ClipDrawCommandsFrom(rowsStart,new(0,g.Header,g.BodyWidth,g.BodyHeight));
        if(g.MaxY>0)
        {
            float len=Thumb(g.BodyHeight,g.BodyHeight,g.MaxY),at=_scrollY/g.MaxY*(g.BodyHeight-len);
            DrawRect(new(g.BodyWidth,g.Header,Rail,g.BodyHeight),new Color(.16f,.18f,.22f));
            DrawRect(new(g.BodyWidth+1,g.Header+at,Rail-2,len),new Color(.38f,.42f,.47f));
        }
        if(g.MaxX>0)
        {
            float len=Thumb(g.BodyWidth,g.BodyWidth,g.MaxX),at=_scrollX/g.MaxX*(g.BodyWidth-len),y=g.Header+g.BodyHeight;
            DrawRect(new(0,y,g.BodyWidth,Rail),new Color(.16f,.18f,.22f));
            DrawRect(new(at,y+1,len,Rail-2),new Color(.38f,.42f,.47f));
        }
        void Text(string text,float x,float y,float width,float height,HorizontalAlignment align,Color color,Font? custom=null,int size=0,TextServer.OverrunBehavior overrun=default)
        {
            var face=custom??font;int px=size>0?Math.Min(size,128):point;
            if(face is null||width<1||text.Length==0||x>=g.BodyWidth||x+width<=0)return;
            var single=text.Replace('\n',' ').Replace('\r',' ');
            if(single.Length>2048)single=single[..2048];
            single=CaptionFit.Trim(face,single,px,width,overrun);
            DrawString(face,new(x,y+(height-face.GetHeight(px))/2+face.GetAscent(px)),single,
                align==HorizontalAlignment.Fill?HorizontalAlignment.Left:align,Math.Min(8192,width),px,color);
        }
    }
}
