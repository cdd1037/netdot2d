namespace Godot;

public sealed class TreeItem:GodotObject
{
    internal sealed class Cell
    {
        public string Text="",Tooltip="";
        public Variant Metadata;
        public Color? Tint;
        public HorizontalAlignment Align;
        public bool Selectable=true;
    }
    private readonly Dictionary<int,Cell> _cells=[];
    private readonly List<TreeItem> _children=[];
    private bool _collapsed,_visible=true;
    private readonly int _generation;
    internal Tree Owner {get;}
    private TreeItem? Parent {get;}
    internal TreeItem(Tree owner,TreeItem? parent,int generation)
        {Owner=owner;Parent=parent;_generation=generation;parent?._children.Add(this);}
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
        At(column).Selectable=selectable;
        if(!selectable&&IsSelected(column))Owner.DeselectAll();
    }
    public bool IsSelectable(int column)=>column>=0&&column<Owner.Columns&&GetCell(column)?.Selectable!=false;
    public void SetTextAlignment(int column,HorizontalAlignment align){At(column).Align=align;Owner.QueueRedraw();}
    public void SetCustomColor(int column,Color color){At(column).Tint=color;Owner.QueueRedraw();}
    public void ClearCustomColor(int column){At(column).Tint=null;Owner.QueueRedraw();}
    public void Select(int column)=>Owner.SelectCell(this,column);
    public void Deselect(int column){if(IsSelected(column))Owner.DeselectAll();}
    public bool IsSelected(int column)=>Current&&Owner.GetSelected()==this&&
        (Owner.SelectMode==Tree.SelectModeEnum.Row||Owner.GetSelectedColumn()==column);
}

public class Tree:Control
{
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
    private TreeItem? _root,_selected;
    private List<Row>? _rows;
    private float _scrollX,_scrollY;
    private int _dragAxis;
    private float _dragAt,_dragValue;
    internal int Generation {get;private set;}
    public Tree()
    {
        FocusMode=FocusModeEnum.All;
        FocusEntered+=QueueRedraw;FocusExited+=()=>{_dragAxis=0;QueueRedraw();};
        VisibilityChanged+=()=>{if(!IsVisibleInTree())_dragAxis=0;};
    }
    public int Columns
    {
        get=>_columnCount;
        set
        {
            if(value is <1 or >512)throw new ArgumentOutOfRangeException(nameof(value));
            if(_columnCount!=value){_columnCount=value;if(_selectedColumn>=value)DeselectAll();InvalidateLayout();QueueRedraw();}
        }
    }
    public bool HideRoot {get=>_hideRoot;set{if(_hideRoot!=value){_hideRoot=value;ItemVisibilityChanged();}}}
    public bool ColumnTitlesVisible {get=>_titles;set{if(_titles!=value){_titles=value;InvalidateLayout();QueueRedraw();}}}
    public SelectModeEnum SelectMode
    {
        get=>_mode;
        set{if(value==SelectModeEnum.Multi)throw new NotSupportedException("Tree multi-selection is outside this profile");_mode=value;QueueRedraw();}
    }
    public event Action? ItemSelected,CellSelected,ItemActivated,NothingSelected;
    public event Action<TreeItem>? ItemCollapsed;
    private Column At(int index)
    {
        if((uint)index>=(uint)Columns)throw new ArgumentOutOfRangeException(nameof(index));
        if(!_columns.TryGetValue(index,out var c))_columns.Add(index,c=new Column());
        return c;
    }
    public void SetColumnTitle(int column,string title){At(column).Title=title;QueueRedraw();}
    public string GetColumnTitle(int column)=>At(column).Title;
    public void SetColumnTitleAlignment(int column,HorizontalAlignment alignment){At(column).Align=alignment;QueueRedraw();}
    public void SetColumnExpandRatio(int column,int ratio){At(column).Ratio=Math.Max(1,ratio);QueueRedraw();}
    public void SetColumnExpand(int column,bool expand){At(column).Expand=expand;QueueRedraw();}
    public void SetColumnCustomMinimumWidth(int column,int width){At(column).Minimum=Math.Max(0,width);QueueRedraw();}
    internal void ItemVisibilityChanged(){_rows=null;QueueRedraw();}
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
    public void DeselectAll(){_selected=null;_selectedColumn=-1;QueueRedraw();}
    public void SetSelected(TreeItem item,int column)=>SelectCell(item,column);
    internal void SelectCell(TreeItem item,int column)
    {
        if(!item.Current||item.Owner!=this||!item.IsSelectable(column))return;
        if(_selected==item&&(_mode==SelectModeEnum.Row||_selectedColumn==column))return;
        _selected=item;_selectedColumn=column;QueueRedraw();
        if(_mode==SelectModeEnum.Row)ItemSelected?.Invoke();else CellSelected?.Invoke();
    }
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
    private readonly record struct Geometry(float[] Widths,float Step,float Header,float BodyWidth,float BodyHeight,float MaxX,float MaxY);
    private Geometry Measure()
    {
        float width=MathF.Max(0,Size.X),height=Math.Max(0,Size.Y-Header),step=RowHeight,rows=Rows().Count*step;
        var widths=new float[Columns];float min=0,total=0;
        for(int i=0;i<widths.Length;i++){var col=At(i);widths[i]=col.Minimum;min+=widths[i];if(col.Expand)total+=col.Ratio;}
        // Scrollbars can make the other axis overflow.
        bool sy=rows>height,sx=min>width-(sy?Rail:0);sy|=rows>height-(sx?Rail:0);
        sx|=min>width-(sy?Rail:0);
        float bodyW=MathF.Max(0,width-(sy?Rail:0)),bodyH=MathF.Max(0,height-(sx?Rail:0));
        float extra=MathF.Max(0,bodyW-min);int last=widths.Length-1;
        for(int i=0;i<widths.Length;i++)
        {
            var c=At(i);
            if(total>0&&c.Expand)widths[i]+=extra*c.Ratio/total;
            else if(total==0&&i==last)widths[i]+=extra;
        }
        float maxX=MathF.Max(0,min-bodyW),maxY=MathF.Max(0,rows-bodyH);
        _scrollX=Math.Clamp(_scrollX,0,maxX);_scrollY=Math.Clamp(_scrollY,0,maxY);
        return new(widths,step,Header,bodyW,bodyH,maxX,maxY);
    }
    public Rect2 GetItemAreaRect(TreeItem item,int column=-1,int buttonIndex=-1)
    {
        var g=Measure();int row=Rows().FindIndex(p=>p.Item==item);
        if(row<0||column>=Columns)return default;
        float x=-_scrollX,width=g.Widths.Sum();
        if(column>=0){for(int i=0;i<column;i++)x+=g.Widths[i];width=g.Widths[column];}
        return new(x,g.Header+row*g.Step-_scrollY,width,g.Step);
    }
    public void ScrollToItem(TreeItem item,bool centerOnItem=false)
    {
        int row=Rows().FindIndex(p=>p.Item==item);
        if(row<0)return;
        var g=Measure();float y=row*g.Step;
        _scrollY=Math.Clamp(centerOnItem?y-(g.BodyHeight-g.Step)/2:
            y<_scrollY?y:y+g.Step>_scrollY+g.BodyHeight?y+g.Step-g.BodyHeight:_scrollY,0,g.MaxY);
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
        if(input is InputEventMouseMotion mm&&_dragAxis!=0)
        {
            if((mm.ButtonMask&MouseButtonMask.Left)==0){_dragAxis=0;return;}
            float delta=_dragAxis==1?mm.Position.Y-_dragAt:mm.Position.X-_dragAt;
            Drag(g,delta);AcceptEvent();return;
        }
        if(input is InputEventMouseButton b)
        {
            if(!b.Pressed){if(b.ButtonIndex==MouseButton.Left&&_dragAxis!=0){_dragAxis=0;AcceptEvent();}return;}
            if(b.ButtonIndex is MouseButton.WheelDown or MouseButton.WheelUp)
            {
                float old=_scrollY;
                _scrollY=Math.Clamp(_scrollY+(b.ButtonIndex==MouseButton.WheelDown?1:-1)*3*g.Step*(float)b.Factor,0,g.MaxY);
                if(_scrollY!=old){QueueRedraw();AcceptEvent();}return;
            }
            if(b.ButtonIndex!=MouseButton.Left)return;
            var p=b.Position;
            if(g.MaxY>0&&p.X>=g.BodyWidth&&p.Y>=g.Header&&p.Y<g.Header+g.BodyHeight)
            {StartDrag(g,1,p.Y-g.Header);AcceptEvent();return;}
            if(g.MaxX>0&&p.Y>=g.Header+g.BodyHeight&&p.X<g.BodyWidth)
            {StartDrag(g,2,p.X);AcceptEvent();return;}
            if(p.Y<g.Header)return;
            var rows=Rows();int row=(int)((p.Y-g.Header+_scrollY)/g.Step),col=ColAt(g,p.X+_scrollX);
            if((uint)row>=(uint)rows.Count||col<0){DeselectAll();NothingSelected?.Invoke();return;}
            var item=rows[row];float x=p.X+_scrollX;
            if(col==0&&item.Item.GetChildCount()>0&&x>=item.Depth*Indent&&x<(item.Depth+1)*Indent)
                Toggle(item.Item);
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

    internal override Vector2 Intrinsic=>new(48,RowHeight+Header);
    internal override void DrawBuiltIn()
    {
        var g=Measure();var box=new Rect2(Vector2.Zero,Size);
        if(FindStyleBox("panel") is {} bg)DrawStyleBox(bg,box);else DrawRect(box,new Color(.096f,.11f,.135f));
        var font=FindThemeFont();int point=FontSize;
        if(_titles)
        {
            DrawRect(new(0,0,g.BodyWidth,g.Header),new Color(.17f,.20f,.24f));
            float x=-_scrollX;
            for(int c=0;c<Columns;c++)
            {
                var col=At(c);
                Text(col.Title,x+5,0,g.Widths[c]-10,g.Header,col.Align,GetThemeColor("title_button_color"));
                x+=g.Widths[c];
                DrawRect(new(x-1,0,1,g.Header),new Color(.25f,.29f,.35f));
            }
        }
        var rows=Rows();
        int first=Math.Min(rows.Count,(int)(_scrollY/g.Step));
        for(int i=first;i<rows.Count;i++)
        {
            var (item,depth)=rows[i];
            float y=g.Header+i*g.Step-_scrollY;if(y>=g.Header+g.BodyHeight)break;
            if(y<g.Header)continue;  // avoid drawing the partial top row over the fixed header
            bool selected=item==_selected;
            float x=-_scrollX;
            for(int c=0;c<Columns;c++)
            {
                float w=g.Widths[c],indent=c==0?(depth+1)*Indent:0;
                if(selected&&(_mode==SelectModeEnum.Row||c==_selectedColumn))
                    DrawRect(new(x,y,w,g.Step),FindThemeColor("selection_color")??new Color(.23f,.36f,.51f));
                if(c==0&&item.GetChildCount()>0)
                {
                    float a=x+depth*Indent+5,b=y+g.Step/2;
                    for(int j=0;j<4;j++)
                        if(item.Collapsed)DrawRect(new(a+j,b-3+j,1,Math.Max(1,7-j*2)),Colors.White);
                        else DrawRect(new(a+j,b-2+j,Math.Max(1,7-j*2),1),Colors.White);
                }
                var cell=item.GetCell(c);
                if(cell is not null)Text(cell.Text,x+5+indent,y,w-10-indent,g.Step,cell.Align,
                    cell.Tint??GetThemeColor(selected?"font_selected_color":"font_color"));
                x+=w;
            }
        }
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
        void Text(string text,float x,float y,float width,float height,HorizontalAlignment align,Color color)
        {
            if(font is null||width<1||text.Length==0||x>=g.BodyWidth||x+width<=0)return;
            var single=text.Replace('\n',' ').Replace('\r',' ');
            if(single.Length>2048)single=single[..2048];
            DrawString(font,new(x,y+(height-font.GetHeight(point))/2+font.GetAscent(point)),single,
                align==HorizontalAlignment.Fill?HorizontalAlignment.Left:align,Math.Min(8192,width),point,color);
        }
    }
}
