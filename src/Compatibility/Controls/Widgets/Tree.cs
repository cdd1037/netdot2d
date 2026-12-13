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
        public TextServer.OverrunBehavior Overrun=TextServer.OverrunBehavior.TrimEllipsis;
        public TreeCellMode Mode;
        public Callable Draw;
        public HorizontalAlignment Align;
        public bool Selectable=true;
    }
    private readonly Dictionary<int,Cell> _cells=[];
    private readonly List<TreeItem> _children=[];
    private Dictionary<StringName,Variant>? _metadata;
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
    public void MoveBefore(TreeItem item)=>MoveRelative(item,0);
    public void MoveAfter(TreeItem item)=>MoveRelative(item,1);
    private void MoveRelative(TreeItem item,int offset)
    {
        if(item==this)return;
        if(!Current||!item.Current||Parent is not {} parent||item.Parent!=parent)
            throw new ArgumentException("expected a sibling in the same tree",nameof(item));
        var siblings=parent._children;
        siblings.RemoveAt(SiblingIndex);
        siblings.Insert(item.SiblingIndex-(SiblingIndex<item.SiblingIndex?1:0)+offset,this);
        for(int i=0;i<siblings.Count;i++)siblings[i].SiblingIndex=i;
        Owner.ItemVisibilityChanged();
    }
    public TreeItem? GetParent()=>Parent;
    public TreeItem[] GetChildren()=>_children.ToArray();
    public TreeItem? GetChild(int index)=>index<0||index>=_children.Count?null:_children[index];
    public TreeItem? GetFirstChild()=>GetChild(0);
    public TreeItem? GetNext()=>Parent?.GetChild(SiblingIndex+1);
    public TreeItem? GetPrev()=>Parent?.GetChild(SiblingIndex-1);
    public int GetChildCount()=>_children.Count;
    public void SetText(int column,string text){At(column).Text=text;Owner.ColumnMinimumChanged();}
    public string GetText(int column)=>GetCell(column)?.Text??"";
    public void SetTooltipText(int column,string tooltip)=>At(column).Tooltip=tooltip;
    public string GetTooltipText(int column)=>GetCell(column)?.Tooltip??"";
    public void SetMeta(StringName name,Variant value)
    {
        if(!Current)throw new InvalidOperationException("tree item was cleared");
        if(value.VariantType==Variant.Type.Nil)_metadata?.Remove(name);
        else (_metadata??=[])[name]=value;
    }
    public Variant GetMeta(StringName name,Variant @default=default)=>_metadata?.GetValueOrDefault(name,@default)??@default;
    public bool HasMeta(StringName name)=>_metadata?.ContainsKey(name)==true;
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
    public void SetCustomFont(int column,Font? font){At(column).Font=font;Owner.ColumnMinimumChanged();}
    public Font? GetCustomFont(int column)=>GetCell(column)?.Font;
    public void SetCustomFontSize(int column,int fontSize){At(column).FontSize=fontSize;Owner.ColumnMinimumChanged();}
    public int GetCustomFontSize(int column)=>GetCell(column)?.FontSize??-1;
    public void SetIcon(int column,Texture2D? icon){At(column).Icon=icon;Owner.ColumnMinimumChanged();}
    public Texture2D? GetIcon(int column)=>GetCell(column)?.Icon;
    public void SetIconRegion(int column,Rect2 region){At(column).IconRegion=region;Owner.ColumnMinimumChanged();}
    public Rect2 GetIconRegion(int column)=>GetCell(column)?.IconRegion??default;
    public void SetIconMaxWidth(int column,int maxWidth){At(column).IconMaxWidth=maxWidth;Owner.ColumnMinimumChanged();}
    public int GetIconMaxWidth(int column)=>GetCell(column)?.IconMaxWidth??0;
    public void SetExpandRight(int column,bool value){At(column).ExpandRight=value;Owner.QueueRedraw();}
    public void SetTextOverrunBehavior(int column,TextServer.OverrunBehavior behavior)
    {At(column).Overrun=behavior;Owner.ColumnMinimumChanged();}
    public TextServer.OverrunBehavior GetTextOverrunBehavior(int column)=>GetCell(column)?.Overrun??TextServer.OverrunBehavior.TrimEllipsis;
    public void SetCellMode(int column,TreeCellMode mode){At(column).Mode=mode;Owner.ColumnMinimumChanged();}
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
        public HorizontalAlignment Align=HorizontalAlignment.Center;
        public int Ratio=1,Minimum;
        public bool ClipContent;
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
    private int[]? _columnMinima;
    private Font? _columnFont;
    private long _columnThemeStamp;
    private Vector2 _geometrySize;
    private (ulong Owner,long Shared,long Local) _layoutStamp;
    private long _geometryThemeStamp;
    private Font? _geometryCaptionFont,_geometryProjectFont;
    private float _scrollX,_scrollY;
    private int _hoveredHeader=-1,_pressedHeader=-1;
    private Vector2? _hoverPosition;
    private readonly HScrollBar _hScroll=new(){ManagedByOwner=true,Visible=false};
    private readonly VScrollBar _vScroll=new(){ManagedByOwner=true,Visible=false};
    internal int Generation {get;private set;}
    public Tree()
    {
        FocusMode=FocusModeEnum.All;
        AddChild(_hScroll,@internal:InternalMode.Back);
        AddChild(_vScroll,@internal:InternalMode.Back);
        _hScroll.ValueChanged+=value=>{_scrollX=(float)value;QueueRedraw();};
        _vScroll.ValueChanged+=value=>{_scrollY=(float)value;QueueRedraw();};
        Resized+=()=>Measure();
        MouseExited+=()=>
        {
            if(_hoverPosition is null&&_hoveredHeader<0)return;
            _hoverPosition=null;_hoveredHeader=-1;QueueRedraw();
        };
        FocusEntered+=QueueRedraw;FocusExited+=()=>{_shiftAnchor=_deferredSelection=null;_pressedHeader=-1;QueueRedraw();};
    }
    public int Columns
    {
        get=>_columnCount;
        set
        {
            if(value is <1 or >512)throw new ArgumentOutOfRangeException(nameof(value));
            if(_columnCount!=value){_columnCount=value;_multiSelection.RemoveWhere(c=>c.Column>=value);
                if(_selectedColumn>=value){_selected=null;_selectedColumn=-1;}ColumnMinimumChanged();}
        }
    }
    public bool HideRoot {get=>_hideRoot;set{if(_hideRoot!=value){_hideRoot=value;ItemVisibilityChanged();}}}
    public bool ColumnTitlesVisible {get=>_titles;set{if(_titles!=value){_titles=value;_hoveredHeader=_pressedHeader=-1;ColumnMinimumChanged();InvalidateLayout();}}}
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
    public bool ScrollHorizontalEnabled {get=>_horizontal;set{if(_horizontal!=value){_horizontal=value;ItemGeometryChanged();InvalidateLayout();}}}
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
    public void SetColumnTitle(int column,string title){At(column).Title=title;ColumnMinimumChanged();}
    public string GetColumnTitle(int column)=>At(column).Title;
    public HorizontalAlignment GetColumnTitleAlignment(int column)=>At(column).Align;
    public void SetColumnTitleAlignment(int column,HorizontalAlignment alignment){At(column).Align=alignment;QueueRedraw();}
    public void SetColumnExpandRatio(int column,int ratio){At(column).Ratio=Math.Max(1,ratio);ItemGeometryChanged();}
    public void SetColumnExpand(int column,bool expand){At(column).Expand=expand;ItemGeometryChanged();}
    public void SetColumnCustomMinimumWidth(int column,int width){At(column).Minimum=Math.Max(0,width);ColumnMinimumChanged();}
    public void SetColumnClipContent(int column,bool clip){At(column).ClipContent=clip;ColumnMinimumChanged();}
    public bool IsColumnClippingContent(int column)=>At(column).ClipContent;
    internal void ItemVisibilityChanged(){_rows=null;ColumnMinimumChanged();}
    internal void ColumnMinimumChanged()
    {
        _columnMinima=null;
        ItemGeometryChanged();
        if(!ScrollHorizontalEnabled)InvalidateLayout();
    }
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
    private float ItemMargin=>Math.Max(0,FindThemeConstant("item_margin")??16);
    private float HorizontalSeparation=>Math.Max(0,FindThemeConstant("h_separation")??4);
    private int HeaderFontSize=>Math.Clamp(GetThemeFontSize("title_button_font_size"),6,128);
    private Font? HeaderFont=>FindThemeFont("title_button_font");
    private StyleBox? HeaderStyle=>FindStyleBox("title_button_normal");
    private float Header
    {
        get
        {
            if(!_titles)return 0;
            var font=HeaderFont;
            return MathF.Ceiling(font?.GetHeight(HeaderFontSize)??HeaderFontSize)+(HeaderStyle?.GetMinimumSize().Y??6);
        }
    }
    private int[] ColumnMinima(Font? font)
    {
        long themeStamp=Godot.Theme.VisualRevision;
        if(_columnMinima is {} cached&&_columnThemeStamp==themeStamp&&_columnFont==font)return cached;
        var minima=new int[Columns];
        var rows=Rows();
        int point=FontSize;
        float headerPadding=HeaderStyle?.GetMinimumSize().X??10;
        var headerFont=_titles?HeaderFont:null;
        int titleSize=_titles?HeaderFontSize:0;
        float indent=ItemMargin,separation=HorizontalSeparation;
        float padding=Math.Max(0,FindThemeConstant("inner_item_margin_left")??0)+
            Math.Max(0,FindThemeConstant("inner_item_margin_right")??0);
        int iconSeparation=GetThemeConstant("icon_h_separation");
        float checkWidth=FindThemeIcon("checked")?.GetSize().X??0;
        float upDownWidth=FindThemeIcon("updown")?.GetSize().X??0;
        float selectWidth=FindThemeIcon("select_arrow")?.GetSize().X??0;
        for(int c=0;c<minima.Length;c++)
        {
            var column=At(c);
            int min=column.Minimum;
            if(_titles)min=Math.Max(min,(int)(TextWidth(headerFont,column.Title,titleSize)+headerPadding));
            if(!column.ClipContent)
                foreach(var (item,depth) in rows)
                {
                    float width=padding+(c==0?(depth+1)*indent:separation);
                    if(item.GetCell(c) is {} cell)
                    {
                        if(cell.Overrun==TextServer.OverrunBehavior.NoTrimming)
                            width+=TextWidth(cell.Font??font,cell.Text,cell.FontSize>0?Math.Min(cell.FontSize,128):point);
                        if(cell.Icon is {} icon)
                        {
                            float iconWidth=cell.IconRegion.HasArea()?cell.IconRegion.Size.X:icon.GetSize().X;
                            width+=(cell.IconMaxWidth>0?Math.Min(iconWidth,cell.IconMaxWidth):iconWidth)+iconSeparation;
                        }
                        if(cell.Mode==TreeItem.TreeCellMode.Check)width+=checkWidth+separation;
                        if(cell.Mode==TreeItem.TreeCellMode.Range)width+=(cell.Text.Length==0?upDownWidth:selectWidth)+separation;
                    }
                    min=Math.Max(min,(int)width);
                }
            minima[c]=min;
        }
        _columnThemeStamp=themeStamp;
        _columnFont=font;
        return _columnMinima=minima;
    }
    private static float TextWidth(Font? font,string text,int point)=>
        font is null||text.Length==0?0:font.GetStringSize(SingleLine(text),fontSize:point).X;
    private static string SingleLine(string text)
    {
        var single=text.Replace('\n',' ').Replace('\r',' ');
        return single.Length>2048?single[..2048]:single;
    }
    private readonly record struct Geometry(float[] Widths,float[] RowOffsets,float Step,float Left,float Top,float HeaderHeight,
        float BodyWidth,float BodyHeight,float MaxX,float MaxY)
    {
        public float Header=>Top+HeaderHeight;
        public bool ContainsX(float x)=>x>=Left&&x<Left+BodyWidth;
    }
    private Geometry Measure()
    {
        var projectFont=Tree?.ProjectFont??SceneTree.Active?.ProjectFont;
        var layoutStamp=LayoutStamp(this);
        if(_geometry is {} cached&&_geometrySize==Size&&_layoutStamp==layoutStamp&&
            _geometryThemeStamp==Godot.Theme.VisualRevision&&_geometryCaptionFont==CaptionFont&&_geometryProjectFont==projectFont)
            return cached;
        _geometrySize=Size;_layoutStamp=layoutStamp;_geometryThemeStamp=Godot.Theme.VisualRevision;
        _geometryCaptionFont=CaptionFont;_geometryProjectFont=projectFont;
        var font=FindThemeFont();
        float fontHeight=MathF.Ceiling(font?.GetHeight(FontSize)??FontSize);
        // Tree separates the minimum content area from the padding above and below a row.
        float rowPadding=2*Math.Max(0,FindThemeConstant("v_separation")??4);
        float step=Math.Max(1,fontHeight+rowPadding),header=Header;
        var style=FindStyleBox("panel");
        var panel=new Rect2(style?.GetOffset()??Vector2.Zero,(Size-(style?.GetMinimumSize()??Vector2.Zero)).Max(Vector2.Zero));
        var bars=ScrollbarLayout.Bounds(this,panel);
        float Width(float bar)=>Math.Max(0,Math.Min(panel.End.X,bars.End.X-bar)-panel.Position.X);
        float Height(float bar)=>Math.Max(0,Math.Min(panel.End.Y,bars.End.Y-bar)-panel.Position.Y-header);
        float width=Width(0),height=Height(0);
        var items=Rows();
        var offsets=new float[items.Count+1];
        for(int i=0;i<items.Count;i++)
            offsets[i+1]=offsets[i]+Math.Max(step,items[i].Item.CustomMinimumHeight+rowPadding);
        float rows=offsets[^1];
        var minima=ColumnMinima(font);
        var widths=new float[Columns];long min=0,total=0;
        for(int i=0;i<widths.Length;i++){var col=At(i);min+=minima[i];if(col.Expand)total+=col.Ratio;}
        // Scrollbars can make the other axis overflow.
        float vw=Math.Min(bars.Size.X,_vScroll.Thickness),hh=Math.Min(bars.Size.Y,_hScroll.Thickness);
        bool sy=rows>height,sx=_horizontal&&min>Width(sy?vw:0);
        sy|=rows>Height(sx?hh:0);
        sx|=_horizontal&&min>Width(sy?vw:0);
        float bodyW=Width(sy?vw:0),bodyH=Height(sx?hh:0);
        // Use the same integer boundaries for drawing, hit testing and GetColumnWidth.
        long extra=(long)bodyW-min;
        for(int i=0;i<widths.Length;i++)
        {
            var c=At(i);
            widths[i]=minima[i]+(c.Expand&&extra>=total?extra*c.Ratio/total:0);
        }
        float maxX=sx?MathF.Max(0,min-bodyW):0,maxY=MathF.Max(0,rows-bodyH);
        _scrollX=Math.Clamp(_scrollX,0,maxX);_scrollY=Math.Clamp(_scrollY,0,maxY);
        var measured=new Geometry(widths,offsets,step,panel.Position.X,panel.Position.Y,header,bodyW,bodyH,maxX,maxY);
        _geometry=measured;
        _hScroll.Place(new(bars.Position.X,bars.End.Y-hh,Math.Max(0,bars.Size.X-(sy?vw:0)),hh));
        _vScroll.Place(new(bars.End.X-vw,bars.Position.Y,vw,Math.Max(0,bars.Size.Y-(sx?hh:0))));
        SyncScrollBars(measured);
        return measured;
    }
    public int GetColumnWidth(int column)=>(int)Measure().Widths[column];
    private void SyncScrollBars(Geometry g)
    {
        Sync(_hScroll,g.BodyWidth,g.MaxX,_scrollX);
        Sync(_vScroll,g.BodyHeight,g.MaxY,_scrollY);
        static void Sync(ScrollBar bar,float page,float limit,float value)
        {
            bool blocked=bar.IsBlockingSignals();
            bar.SetBlockSignals(true);
            bar.Page=page;
            bar.MaxValue=page+limit;
            bar.SetValueNoSignal(value);
            bar.SetBlockSignals(blocked);
            bar.Visible=limit>0&&page>0;
        }
    }
    public Vector2 GetScroll(){Measure();return new(_scrollX,_scrollY);}
    public Rid GetCustomDrawingCanvasItem()=>GetCanvasItem();
    public TreeItem? GetItemAtPosition(Vector2 position)
    {
        var g=Measure();int row=RowAtPoint(g,position);
        return row>=0&&ColumnAtPoint(g,position.X)>=0?Rows()[row].Item:null;
    }
    public override string _GetTooltip(Vector2 atPosition)
    {
        var g=Measure();int row=RowAtPoint(g,atPosition),column=ColumnAtPoint(g,atPosition.X);
        if(row<0||column<0||Rows()[row].Item.GetCell(column) is not {} cell)return base._GetTooltip(atPosition);
        if(cell.Tooltip.Length>0)return cell.Tooltip;
        if(AutoTooltip&&(cell.Font??FindThemeFont()) is {} font&&cell.Text.Length is >0 and <=2048&&
            font.GetStringSize(cell.Text,fontSize:cell.FontSize>0?cell.FontSize:FontSize).X>g.Widths[column]-10)
            return cell.Text;
        return base._GetTooltip(atPosition);
    }
    private int RowAtPoint(Geometry g,Vector2 p)=>!g.ContainsX(p.X)||p.Y<g.Header||p.Y>=g.Header+g.BodyHeight?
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
        float x=g.Left-_scrollX,width=g.Widths.Sum();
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
        _vScroll.SetValueNoSignal(_scrollY);
        QueueRedraw();
    }
    public void EnsureCursorIsVisible()
    {
        if(_selected is not {} item||!Rows().Any(row=>row.Item==item))return;
        ScrollToItem(item);
        int column=_selectedColumn;
        if((uint)column>=(uint)Columns)return;
        var g=Measure();
        float left=0;
        for(int i=0;i<column;i++)left+=g.Widths[i];
        float right=left+g.Widths[column];
        _scrollX=Math.Clamp(left<_scrollX?left:right>_scrollX+g.BodyWidth?
            Math.Min(left,right-g.BodyWidth):_scrollX,0,g.MaxX);
        _hScroll.SetValueNoSignal(_scrollX);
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
    private int ColumnAtPoint(Geometry g,float x)=>g.ContainsX(x)?ColAt(g,x-g.Left+_scrollX):-1;
    private int HeaderAt(Geometry g,Vector2 p)=>p.Y>=g.Top&&p.Y<g.Header?ColumnAtPoint(g,p.X):-1;
    public override void _GuiInput(InputEvent input)
    {
        var g=Measure();
        if(input is InputEventMouse mouse)
        {
            int hovered=HeaderAt(g,mouse.Position);
            bool rowChanged=_hoverPosition is not {} previous || RowAtPoint(g,previous)!=RowAtPoint(g,mouse.Position) ||
                (_mode!=SelectModeEnum.Row&&ColumnAtPoint(g,previous.X)!=ColumnAtPoint(g,mouse.Position.X));
            _hoverPosition=mouse.Position;
            if(rowChanged||_hoveredHeader!=hovered){_hoveredHeader=hovered;QueueRedraw();}
        }
        if(input is InputEventKey {Pressed:false,Keycode:Key.Shift})_shiftAnchor=null;
        if(input is InputEventMouseButton b)
        {
            if(!b.Pressed)
            {
                if(b.ButtonIndex is MouseButton.Left or MouseButton.Right)
                {
                    if(_pressedHeader>=0){_pressedHeader=-1;QueueRedraw();}
                    int column=HeaderAt(g,b.Position);
                    if(column>=0){ColumnTitleClicked?.Invoke(column,(long)b.ButtonIndex);AcceptEvent();}
                }
                if(b.ButtonIndex==MouseButton.Left)
                {
                    if(_deferredSelection is {} deferred)
                    {_deferredSelection=null;SetSelected(deferred,_deferredColumn);AcceptEvent();}
                }
                return;
            }
            if(b.ButtonIndex is MouseButton.WheelDown or MouseButton.WheelUp)
            {
                float old=_scrollY;
                _scrollY=Math.Clamp(_scrollY+(b.ButtonIndex==MouseButton.WheelDown?1:-1)*3*g.Step*(float)b.Factor,0,g.MaxY);
                if(_scrollY!=old){_vScroll.SetValueNoSignal(_scrollY);QueueRedraw();AcceptEvent();}return;
            }
            if(b.ButtonIndex is not (MouseButton.Left or MouseButton.Right))return;
            var p=b.Position;
            if(p.Y>=g.Top&&p.Y<g.Header&&g.ContainsX(p.X))
            {
                _pressedHeader=HeaderAt(g,p);
                QueueRedraw();
                if(_pressedHeader>=0)AcceptEvent();
                return;
            }
            if(_pressedHeader>=0){_pressedHeader=-1;QueueRedraw();}
            if(b.ButtonIndex==MouseButton.Right)
            {
                int index=RowAtPoint(g,p),column=ColumnAtPoint(g,p.X);
                if(AllowRmbSelect&&index>=0&&column>=0)
                {SelectCell(Rows()[index].Item,column);AcceptEvent();}
                return;
            }
            if(p.Y<g.Header)return;
            var rows=Rows();int row=RowAtPoint(g,p),col=ColumnAtPoint(g,p.X);
            if((uint)row>=(uint)rows.Count||col<0)
            {
                if(_mode!=SelectModeEnum.Multi){DeselectAll();NothingSelected?.Invoke();}
                else if(!b.ShiftPressed&&!Command(b))NothingSelected?.Invoke();
                return;
            }
            var item=rows[row];float x=p.X-g.Left+_scrollX;
            float indent=ItemMargin;
            if(!_hideFolding&&col==0&&item.Item.GetChildCount()>0&&x>=item.Depth*indent&&x<(item.Depth+1)*indent)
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
        int jump=key.Keycode is Key.Pageup or Key.Pagedown?Math.Max(1,(int)(Size.Y/Measure().Step)-1):1;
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

    internal override Vector2 Intrinsic
    {
        get
        {
            float width=_vScroll.Thickness;
            if(!ScrollHorizontalEnabled)
                foreach(int minimum in ColumnMinima(FindThemeFont()))width+=minimum;
            return new Vector2(width, Header+(ScrollHorizontalEnabled?_hScroll.Thickness:0))+(FindStyleBox("panel")?.GetMinimumSize()??default);
        }
    }
    internal override void DrawBuiltIn()
    {
        var g=Measure();var box=new Rect2(Vector2.Zero,Size);
        if(FindStyleBox("panel") is {} bg)DrawStyleBox(bg,box);else DrawRect(box,new Color(.096f,.11f,.135f));
        var font=FindThemeFont();int point=FontSize;
        int rowsStart=DrawCommandCount;
        var rows=Rows();
        float itemMargin=ItemMargin,separation=HorizontalSeparation;
        float innerLeft=Math.Max(0,FindThemeConstant("inner_item_margin_left")??0);
        float innerRight=Math.Max(0,FindThemeConstant("inner_item_margin_right")??0);
        float innerTop=Math.Max(0,FindThemeConstant("inner_item_margin_top")??0);
        float innerBottom=Math.Max(0,FindThemeConstant("inner_item_margin_bottom")??0);
        int first=Math.Max(0,RowAtOffset(g,_scrollY));
        int hoverRow=-1,hoverColumn=-1;
        if(_hoverPosition is {} pointer)
        {
            hoverRow=RowAtPoint(g,pointer);
            hoverColumn=ColumnAtPoint(g,pointer.X);
            if(hoverColumn<0)hoverRow=-1;
        }
        bool focused=HasFocus();
        var selectedStyle=(focused?FindStyleBox("selected_focus"):null)??FindStyleBox("selected");
        var hoverSelected=(focused?FindStyleBox("hovered_selected_focus"):FindStyleBox("hovered_selected"))??selectedStyle;
        var hoverStyle=FindStyleBox("hovered");
        var cursorStyle=_mode==SelectModeEnum.Multi?FindStyleBox(focused?"cursor":"cursor_unfocused"):null;
        var selectedInk=GetThemeColor("font_selected_color");
        var defaultInk=GetThemeColor("font_color");
        var hoverInk=FindThemeColor("font_hovered_color")??defaultInk;
        var hoverSelectedInk=FindThemeColor("font_hovered_selected_color")??selectedInk;
        float rowWidth=g.Widths.Sum();
        for(int i=first;i<rows.Count;i++)
        {
            var (item,depth)=rows[i];
            float height=g.RowOffsets[i+1]-g.RowOffsets[i];
            float y=g.Header+g.RowOffsets[i]-_scrollY;if(y>=g.Header+g.BodyHeight)break;
            float x=g.Left-_scrollX;
            StyleBox? rowStyle=_mode!=SelectModeEnum.Row?null:
                item==_selected?(i==hoverRow?hoverSelected:selectedStyle):i==hoverRow?hoverStyle:null;
            if(rowStyle is not null)DrawStyleBox(rowStyle,new(x,y,rowWidth,height));
            for(int c=0;c<Columns;)
            {
                var cell=item.GetCell(c);
                int end=c+1;
                float w=g.Widths[c];
                if(cell?.ExpandRight==true)
                {
                    // A spanning cell owns the covered columns, including their background.
                    while(end<Columns&&item.GetCell(end) is null or {Mode:TreeItem.TreeCellMode.String,Text.Length:0,Icon:null})
                        w+=g.Widths[end++];
                }
                float indent=c==0?depth*itemMargin+(_hideFolding?separation:itemMargin):separation;
                if(cell?.Background is {} tint)DrawRect(new(x,y,w,height),tint,!cell.BackgroundOutline);
                bool selected=item.IsSelected(c),hovered=i==hoverRow&&(_mode==SelectModeEnum.Row||hoverColumn>=c&&hoverColumn<end);
                if(rowStyle is null)
                {
                    var style=selected?(hovered?hoverSelected:selectedStyle):hovered?hoverStyle:null;
                    if(style is not null)DrawStyleBox(style,new(x,y,w,height));
                    else if(selected)DrawRect(new(x,y,w,height),FindThemeColor("selection_color")??new Color(.23f,.36f,.51f));
                }
                if(!_hideFolding&&c==0&&item.GetChildCount()>0)
                {
                    if(FindThemeIcon(item.Collapsed?"arrow_collapsed":"arrow") is {} fold)
                    {
                        var size=fold.GetSize();
                        if(size.X>0&&size.Y>0&&itemMargin>0)
                        {
                            size*=Math.Min(1,Math.Min(itemMargin/size.X,height/size.Y));
                            DrawTextureRect(fold,new(x+depth*itemMargin+(itemMargin-size.X)/2,y+(height-size.Y)/2,size.X,size.Y),false);
                        }
                    }
                    else
                    {
                        float a=x+(depth+1)*itemMargin-11,b=y+height/2;
                        for(int j=0;j<4;j++)
                            if(item.Collapsed)DrawRect(new(a+j,b-3+j,1,Math.Max(1,7-j*2)),Colors.White);
                            else DrawRect(new(a+j,b-2+j,Math.Max(1,7-j*2),1),Colors.White);
                    }
                }
                if(cell is not null)
                {
                    float left=x+indent+innerLeft,available=Math.Max(0,w-indent-innerLeft-innerRight);
                    float top=y+innerTop,contentHeight=Math.Max(0,height-innerTop-innerBottom);
                    if(cell.Mode==TreeItem.TreeCellMode.Custom&&cell.Draw.TwoArguments is not null)
                        cell.Draw.Call(item,new Rect2(left,top,available,contentHeight));
                    if(cell.Icon is {} icon&&available>0&&contentHeight>0)
                    {
                        bool region=cell.IconRegion.Size.X>0&&cell.IconRegion.Size.Y>0;
                        var source=region?cell.IconRegion:new Rect2(Vector2.Zero,icon.GetSize());
                        var size=source.Size;
                        if(size.X>0&&size.Y>0)
                        {
                            float maxWidth=cell.IconMaxWidth>0?Math.Min(available,cell.IconMaxWidth):available;
                            size*=Math.Min(1,Math.Min(maxWidth/size.X,contentHeight/size.Y));
                            DrawTextureRectRegion(icon,new(left,top+(contentHeight-size.Y)/2,size.X,size.Y),source);
                            float advance=size.X+GetThemeConstant("icon_h_separation");
                            left+=advance;available-=advance;
                        }
                    }
                    if(cell.Mode!=TreeItem.TreeCellMode.Icon)
                        Text(cell.Text,left,top,available,contentHeight,cell.Align,
                            cell.Tint??(selected?(hovered?hoverSelectedInk:selectedInk):hovered?hoverInk:defaultInk),cell.Font,cell.FontSize,cell.Overrun);
                }
                if(_mode==SelectModeEnum.Multi&&item==_selected&&_selectedColumn>=c&&_selectedColumn<end)
                {
                    if(cursorStyle is not null)DrawStyleBox(cursorStyle,new(x,y,w,height));
                    else if(focused)DrawRect(new(x,y,w,height),FindThemeColor("font_color")??Colors.White,false,1);
                }
                x+=w;c=end;
            }
        }
        ClipDrawCommandsFrom(rowsStart,new(g.Left,g.Header,g.BodyWidth,g.BodyHeight));
        void Text(string text,float x,float y,float width,float height,HorizontalAlignment align,Color color,Font? custom=null,int size=0,TextServer.OverrunBehavior overrun=default)
        {
            var face=custom??font;int px=size>0?Math.Min(size,128):point;
            if(face is null||width<1||text.Length==0||x>=g.Left+g.BodyWidth||x+width<=g.Left)return;
            var single=CaptionFit.Trim(face,SingleLine(text),px,width,overrun);
            TextOutline.Resolve(this).Draw(this,face,new(x,y+(height-face.GetHeight(px))/2+face.GetAscent(px)),single,
                px,color,Math.Min(8192,width),align==HorizontalAlignment.Fill?HorizontalAlignment.Left:align);
        }
    }
    internal override void DrawBuiltInOverlay()
    {
        if(HasFocus()&&FindStyleBox("focus") is {} focus)DrawStyleBox(focus,new(Vector2.Zero,Size));
        if(!_titles)return;
        var g=Measure();
        int headerStart=DrawCommandCount;
        var normal=HeaderStyle;
        if(normal is null)DrawRect(new(g.Left,g.Top,g.BodyWidth,g.HeaderHeight),new Color(.17f,.20f,.24f));
        var titleFont=HeaderFont;
        int size=HeaderFontSize;
        var titleColor=GetThemeColor("title_button_color");
        float x=g.Left-_scrollX;
        for(int c=0;c<Columns;c++)
        {
            var col=At(c);
            var style=c==_pressedHeader?FindStyleBox("title_button_pressed")??normal:
                c==_hoveredHeader?FindStyleBox("title_button_hover")??normal:normal;
            if(style is not null)DrawStyleBox(style,new(x,g.Top,g.Widths[c],g.HeaderHeight));
            if(titleFont is not null&&col.Title.Length!=0)
            {
                float clip=Math.Min(8192,g.Widths[c]-(style?.GetMinimumSize().X??10));
                if(clip>0)
                {
                    string title=SingleLine(col.Title);
                    float margin=style?.GetMargin(Side.Left)??5;
                    var textSize=titleFont.GetStringSize(title,width:clip,fontSize:size);
                    float left=col.Align switch
                    {
                        HorizontalAlignment.Left=>margin,
                        HorizontalAlignment.Right=>g.Widths[c]-margin-textSize.X,
                        _=>(g.Widths[c]-textSize.X)/2
                    };
                    float baseline=g.Top+MathF.Truncate((g.HeaderHeight-textSize.Y)/2)+titleFont.GetAscent(size);
                    var at=new Vector2(x+left,baseline);
                    TextOutline.Resolve(this).DrawOutline(this,titleFont,at,title,size,clip,subpixel:true);
                    DrawSubpixelString(titleFont,at,title,clip,size,titleColor);
                }
            }
            x+=g.Widths[c];
            if(style is null)DrawRect(new(x-1,g.Top,1,g.HeaderHeight),new Color(.25f,.29f,.35f));
        }
        ClipDrawCommandsFrom(headerStart,new(g.Left,g.Top,g.BodyWidth,g.HeaderHeight));
    }
}
