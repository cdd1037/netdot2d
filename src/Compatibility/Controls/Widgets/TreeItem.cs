namespace Godot;

public sealed class TreeItem : GodotObject
{
    public enum TreeCellMode { String, Check, Range, Icon, Custom }
    internal sealed class Cell
    {
        public string Text = "", Tooltip = "";
        public Variant Metadata;
        public Color? Tint, Background;
        public Font? Font;
        public Texture2D? Icon;
        public Rect2 IconRegion;
        public int FontSize, IconMaxWidth;
        public bool BackgroundOutline, ExpandRight;
        public TextServer.OverrunBehavior Overrun = TextServer.OverrunBehavior.TrimEllipsis;
        public TreeCellMode Mode;
        public Callable Draw;
        public HorizontalAlignment Align;
        public bool Selectable = true;
    }
    private readonly Dictionary<int, Cell> _cells = [];
    private readonly List<TreeItem> _children = [];
    private Dictionary<StringName, Variant>? _metadata;
    private bool _collapsed, _visible = true;
    private readonly int _generation;
    internal Tree Owner { get; }
    private TreeItem? Parent { get; }
    internal int SiblingIndex { get; private set; }
    internal int VisibleRow { get; set; } = -1;
    internal TreeItem(Tree owner, TreeItem? parent, int generation)
    { Owner = owner; Parent = parent; _generation = generation; SiblingIndex = parent?._children.Count ?? 0; parent?._children.Add(this); }
    internal bool Current => _generation == Owner.Generation && !Owner.IsFreed;
    internal IReadOnlyList<TreeItem> Children => _children;
    internal Cell? GetCell(int column) => _cells.GetValueOrDefault(column);
    private Cell At(int column)
    {
        if ((uint)column >= (uint)Owner.Columns) throw new ArgumentOutOfRangeException(nameof(column));
        if (!Current) throw new InvalidOperationException("tree item was cleared");
        if (!_cells.TryGetValue(column, out var cell)) _cells.Add(column, cell = new Cell());
        return cell;
    }
    public bool Collapsed { get => _collapsed; set { if (_collapsed != value) { _collapsed = value; Owner.ItemVisibilityChanged(); } } }
    public bool Visible { get => _visible; set { if (_visible != value) { _visible = value; Owner.ItemVisibilityChanged(); } } }
    public int CustomMinimumHeight
    {
        get => _minimumHeight;
        set { int height = Math.Max(0, value); if (_minimumHeight != height) { _minimumHeight = height; Owner.ItemGeometryChanged(); } }
    }
    private int _minimumHeight;
    public Tree GetTree() => Owner;
    public TreeItem CreateChild(int index = -1) => Owner.CreateItem(this, index);
    public int GetIndex() => SiblingIndex;
    public void MoveBefore(TreeItem item) => MoveRelative(item, 0);
    public void MoveAfter(TreeItem item) => MoveRelative(item, 1);
    private void MoveRelative(TreeItem item, int offset)
    {
        if (item == this) return;
        if (!Current || !item.Current || Parent is not { } parent || item.Parent != parent)
            throw new ArgumentException("expected a sibling in the same tree", nameof(item));
        var siblings = parent._children;
        int from = SiblingIndex;
        int to = item.SiblingIndex - (from < item.SiblingIndex ? 1 : 0) + offset;
        if (from == to) return;
        siblings.RemoveAt(from);
        siblings.Insert(to, this);
        int last = Math.Max(from, to);
        for (int i = Math.Min(from, to); i <= last; i++) siblings[i].SiblingIndex = i;
        Owner.ItemVisibilityChanged();
    }
    public TreeItem? GetParent() => Parent;
    public TreeItem[] GetChildren() => _children.ToArray();
    public TreeItem? GetChild(int index) => index < 0 || index >= _children.Count ? null : _children[index];
    public TreeItem? GetFirstChild() => GetChild(0);
    public TreeItem? GetNext() => Parent?.GetChild(SiblingIndex + 1);
    public TreeItem? GetPrev() => Parent?.GetChild(SiblingIndex - 1);
    public int GetChildCount() => _children.Count;
    public void SetText(int column, string text) { At(column).Text = text; Owner.ColumnMinimumChanged(); }
    public string GetText(int column) => GetCell(column)?.Text ?? "";
    public void SetTooltipText(int column, string tooltip) => At(column).Tooltip = tooltip;
    public string GetTooltipText(int column) => GetCell(column)?.Tooltip ?? "";
    public void SetMeta(StringName name, Variant value)
    {
        if (!Current) throw new InvalidOperationException("tree item was cleared");
        if (value.VariantType == Variant.Type.Nil) _metadata?.Remove(name);
        else (_metadata ??= [])[name] = value;
    }
    public Variant GetMeta(StringName name, Variant @default = default) => _metadata?.GetValueOrDefault(name, @default) ?? @default;
    public bool HasMeta(StringName name) => _metadata?.ContainsKey(name) == true;
    public void SetMetadata(int column, Variant metadata) => At(column).Metadata = metadata;
    public Variant GetMetadata(int column) => GetCell(column)?.Metadata ?? default;
    public void SetSelectable(int column, bool selectable)
    {
        bool clear = !selectable && Owner.SelectMode != Tree.SelectModeEnum.Multi && IsSelected(column);
        At(column).Selectable = selectable;
        if (clear) Owner.DeselectAll(); else Owner.QueueRedraw();
    }
    public bool IsSelectable(int column) => column >= 0 && column < Owner.Columns && GetCell(column)?.Selectable != false;
    public void SetTextAlignment(int column, HorizontalAlignment align) { At(column).Align = align; Owner.QueueRedraw(); }
    public HorizontalAlignment GetTextAlignment(int column) => GetCell(column)?.Align ?? HorizontalAlignment.Left;
    public Color GetCustomColor(int column) => GetCell(column)?.Tint ?? default;
    public void SetCustomBgColor(int column, Color color, bool justOutline = false)
    { var cell = At(column); cell.Background = color; cell.BackgroundOutline = justOutline; Owner.QueueRedraw(); }
    public void ClearCustomBgColor(int column) { At(column).Background = null; Owner.QueueRedraw(); }
    public void SetCustomFont(int column, Font? font) { At(column).Font = font; Owner.ColumnMinimumChanged(); }
    public Font? GetCustomFont(int column) => GetCell(column)?.Font;
    public void SetCustomFontSize(int column, int fontSize) { At(column).FontSize = fontSize; Owner.ColumnMinimumChanged(); }
    public int GetCustomFontSize(int column) => GetCell(column)?.FontSize ?? -1;
    public void SetIcon(int column, Texture2D? icon) { At(column).Icon = icon; Owner.ColumnMinimumChanged(); }
    public Texture2D? GetIcon(int column) => GetCell(column)?.Icon;
    public void SetIconRegion(int column, Rect2 region) { At(column).IconRegion = region; Owner.ColumnMinimumChanged(); }
    public Rect2 GetIconRegion(int column) => GetCell(column)?.IconRegion ?? default;
    public void SetIconMaxWidth(int column, int maxWidth) { At(column).IconMaxWidth = maxWidth; Owner.ColumnMinimumChanged(); }
    public int GetIconMaxWidth(int column) => GetCell(column)?.IconMaxWidth ?? 0;
    public void SetExpandRight(int column, bool value) { At(column).ExpandRight = value; Owner.QueueRedraw(); }
    public void SetTextOverrunBehavior(int column, TextServer.OverrunBehavior behavior)
    { At(column).Overrun = behavior; Owner.ColumnMinimumChanged(); }
    public TextServer.OverrunBehavior GetTextOverrunBehavior(int column) => GetCell(column)?.Overrun ?? TextServer.OverrunBehavior.TrimEllipsis;
    public void SetCellMode(int column, TreeCellMode mode) { At(column).Mode = mode; Owner.ColumnMinimumChanged(); }
    public void SetCustomDrawCallback(int column, Callable callback) { At(column).Draw = callback; Owner.QueueRedraw(); }
    public void SetCustomColor(int column, Color color) { At(column).Tint = color; Owner.QueueRedraw(); }
    public void ClearCustomColor(int column) { At(column).Tint = null; Owner.QueueRedraw(); }
    public void Select(int column) => Select(column, true);
    public void Select(int column, bool setAsCursor) => Owner.SelectCell(this, column, setAsCursor);
    public void Deselect(int column) => Owner.DeselectCell(this, column);
    public bool IsSelected(int column) => Owner.IsCellSelected(this, column);
}
