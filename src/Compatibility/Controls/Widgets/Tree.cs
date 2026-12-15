namespace Godot;

public partial class Tree : Control
{
    internal override bool ClipsBuiltInDrawing => true;
    public enum SelectModeEnum { Single, Row, Multi }
    private sealed class Column
    {
        public string Title = "";
        public HorizontalAlignment Align = HorizontalAlignment.Center;
        public int Ratio = 1, Minimum;
        public bool ClipContent;
        public bool Expand = true;
    }
    private readonly Dictionary<int, Column> _columns = [];
    private int _columnCount = 1, _selectedColumn = -1;
    private bool _hideRoot, _titles;
    private SelectModeEnum _mode;
    // In Multi the cursor and selected cells are independent.
    private TreeItem? _root, _selected, _shiftAnchor, _deferredSelection;
    private int _deferredColumn;
    private readonly HashSet<(TreeItem Item, int Column)> _multiSelection = [];
    private readonly HScrollBar _hScroll = new() { ManagedByOwner = true, Visible = false };
    private readonly VScrollBar _vScroll = new() { ManagedByOwner = true, Visible = false };
    internal int Generation { get; private set; }
    public Tree()
    {
        FocusMode = FocusModeEnum.All;
        AddChild(_hScroll, @internal: InternalMode.Back);
        AddChild(_vScroll, @internal: InternalMode.Back);
        _hScroll.ValueChanged += value => { _scrollX = (float)value; QueueRedraw(); };
        _vScroll.ValueChanged += value => { _scrollY = (float)value; QueueRedraw(); };
        Resized += () => Measure();
        MouseExited += () =>
        {
            if (_hoverPosition is null && _hoveredHeader < 0) return;
            _hoverPosition = null; _hoveredHeader = -1; QueueRedraw();
        };
        FocusEntered += QueueRedraw; FocusExited += () => { _shiftAnchor = _deferredSelection = null; _pressedHeader = -1; QueueRedraw(); };
    }
    public int Columns
    {
        get => _columnCount;
        set
        {
            if (value is < 1 or > 512) throw new ArgumentOutOfRangeException(nameof(value));
            if (_columnCount != value)
            {
                _columnCount = value; _multiSelection.RemoveWhere(c => c.Column >= value);
                if (_selectedColumn >= value) { _selected = null; _selectedColumn = -1; }
                ColumnMinimumChanged();
            }
        }
    }
    public bool HideRoot { get => _hideRoot; set { if (_hideRoot != value) { _hideRoot = value; ItemVisibilityChanged(); } } }
    public bool ColumnTitlesVisible { get => _titles; set { if (_titles != value) { _titles = value; _hoveredHeader = _pressedHeader = -1; ColumnMinimumChanged(); InvalidateLayout(); } } }
    public SelectModeEnum SelectMode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            if (value == SelectModeEnum.Multi && _selected is { } item)
                for (int i = 0; i < Columns; i++) if (IsCellSelected(item, i)) _multiSelection.Add((item, i));
            if (value != SelectModeEnum.Multi) _multiSelection.Clear();
            _shiftAnchor = _deferredSelection = null;
            _mode = value; QueueRedraw();
        }
    }
    public bool AllowRmbSelect { get; set; }
    public bool AutoTooltip { get; set; } = true;
    public bool HideFolding { get => _hideFolding; set { _hideFolding = value; QueueRedraw(); } }
    public bool ScrollHorizontalEnabled { get => _horizontal; set { if (_horizontal != value) { _horizontal = value; ItemGeometryChanged(); InvalidateLayout(); } } }
    private bool _hideFolding, _horizontal = true;
    public event Action<long, long>? ColumnTitleClicked;
    public event Action? ItemSelected, CellSelected, ItemActivated, NothingSelected;
    public event Action<TreeItem>? ItemCollapsed;
    public event Action<TreeItem, long, bool>? MultiSelected;
    private Column At(int index)
    {
        if ((uint)index >= (uint)Columns) throw new ArgumentOutOfRangeException(nameof(index));
        if (!_columns.TryGetValue(index, out var c)) _columns.Add(index, c = new Column());
        return c;
    }
    public void SetColumnTitle(int column, string title) { At(column).Title = title; ColumnMinimumChanged(); }
    public string GetColumnTitle(int column) => At(column).Title;
    public HorizontalAlignment GetColumnTitleAlignment(int column) => At(column).Align;
    public void SetColumnTitleAlignment(int column, HorizontalAlignment alignment) { At(column).Align = alignment; QueueRedraw(); }
    public void SetColumnExpandRatio(int column, int ratio) { At(column).Ratio = Math.Max(1, ratio); ItemGeometryChanged(); }
    public void SetColumnExpand(int column, bool expand) { At(column).Expand = expand; ItemGeometryChanged(); }
    public void SetColumnCustomMinimumWidth(int column, int width) { At(column).Minimum = Math.Max(0, width); ColumnMinimumChanged(); }
    public void SetColumnClipContent(int column, bool clip) { At(column).ClipContent = clip; ColumnMinimumChanged(); }
    public bool IsColumnClippingContent(int column) => At(column).ClipContent;
    public TreeItem CreateItem(TreeItem? parent = null, int index = -1)
    {
        if (index != -1) throw new NotSupportedException("insert-index TreeItem creation");
        parent ??= _root;
        if (parent is not null && (parent.Owner != this || !parent.Current)) throw new ArgumentException("parent is not in this tree", nameof(parent));
        var item = new TreeItem(this, parent, Generation);
        _root ??= item; ItemVisibilityChanged(); return item;
    }
    public TreeItem? GetRoot() => _root;
    public void Clear()
    {
        Generation++; _root = null; _scrollY = _scrollX = 0; DeselectAll(); ItemVisibilityChanged();
    }
}
