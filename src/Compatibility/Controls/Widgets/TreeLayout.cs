namespace Godot;

public partial class Tree
{
    private record struct Row(TreeItem Item, int Depth);

    private List<Row>? _rows;
    private Geometry? _geometry;
    private int[]? _columnMinima;
    private Font? _columnFont;
    private long _columnThemeStamp;
    private Vector2 _geometrySize;
    private (ulong Owner, long Shared, long Local) _layoutStamp;
    private long _geometryThemeStamp;
    private Font? _geometryCaptionFont, _geometryProjectFont;
    private float _scrollX, _scrollY;

    internal void ItemVisibilityChanged() { _rows = null; ColumnMinimumChanged(); }
    internal void ColumnMinimumChanged()
    {
        _columnMinima = null;
        ItemGeometryChanged();
        if (!ScrollHorizontalEnabled) InvalidateLayout();
    }
    internal void ItemGeometryChanged() { _geometry = null; QueueRedraw(); }

    private List<Row> Rows()
    {
        if (_rows is { } existing) return existing;
        List<Row> rows = [];
        if (_root is not { } r) return _rows = rows;
        var pending = new Stack<Row>(); pending.Push(new(r, _hideRoot ? -1 : 0));
        while (pending.TryPop(out var row))
        {
            if (!row.Item.Visible) continue;
            if (row.Depth >= 0)
            {
                row.Item.VisibleRow = rows.Count;
                rows.Add(row);
            }
            if (row.Depth < 0 || !row.Item.Collapsed)
                for (int i = row.Item.Children.Count - 1; i >= 0; i--) pending.Push(new(row.Item.Children[i], row.Depth + 1));
        }
        return _rows = rows;
    }
    private int RowIndex(TreeItem? item)
    {
        if (item is null || !Owns(item)) return -1;
        var rows = Rows();
        int row = item.VisibleRow;
        // Hidden and collapsed items may remember a previous row. Identity
        // validation lets us skip walking hidden subtrees just to clear indices.
        return (uint)row < (uint)rows.Count && rows[row].Item == item ? row : -1;
    }

    private int FontSize => Math.Clamp(GetThemeFontSize("font_size"), 6, 128);
    private float ItemMargin => Math.Max(0, FindThemeConstant("item_margin") ?? 16);
    private float HorizontalSeparation => Math.Max(0, FindThemeConstant("h_separation") ?? 4);
    private int HeaderFontSize => Math.Clamp(GetThemeFontSize("title_button_font_size"), 6, 128);
    private Font? HeaderFont => FindThemeFont("title_button_font");
    private StyleBox? HeaderStyle => FindStyleBox("title_button_normal");
    private float Header
    {
        get
        {
            if (!_titles) return 0;
            var font = HeaderFont;
            return MathF.Ceiling(font?.GetHeight(HeaderFontSize) ?? HeaderFontSize) + (HeaderStyle?.GetMinimumSize().Y ?? 6);
        }
    }
    private int[] ColumnMinima(Font? font)
    {
        long themeStamp = Godot.Theme.VisualRevision;
        if (_columnMinima is { } cached && _columnThemeStamp == themeStamp && _columnFont == font) return cached;
        var minima = new int[Columns];
        var rows = Rows();
        int point = FontSize;
        float headerPadding = HeaderStyle?.GetMinimumSize().X ?? 10;
        var headerFont = _titles ? HeaderFont : null;
        int titleSize = _titles ? HeaderFontSize : 0;
        float indent = ItemMargin, separation = HorizontalSeparation;
        float padding = Math.Max(0, FindThemeConstant("inner_item_margin_left") ?? 0) +
            Math.Max(0, FindThemeConstant("inner_item_margin_right") ?? 0);
        int iconSeparation = GetThemeConstant("icon_h_separation");
        float checkWidth = FindThemeIcon("checked")?.GetSize().X ?? 0;
        float upDownWidth = FindThemeIcon("updown")?.GetSize().X ?? 0;
        float selectWidth = FindThemeIcon("select_arrow")?.GetSize().X ?? 0;
        for (int c = 0; c < minima.Length; c++)
        {
            var column = At(c);
            int min = column.Minimum;
            if (_titles) min = Math.Max(min, (int)(TextWidth(headerFont, column.Title, titleSize) + headerPadding));
            if (!column.ClipContent)
                foreach (var (item, depth) in rows)
                {
                    float width = padding + (c == 0 ? (depth + 1) * indent : separation);
                    if (item.GetCell(c) is { } cell)
                    {
                        if (cell.Overrun == TextServer.OverrunBehavior.NoTrimming)
                            width += TextWidth(cell.Font ?? font, cell.Text, cell.FontSize > 0 ? Math.Min(cell.FontSize, 128) : point);
                        if (cell.Icon is { } icon)
                        {
                            float iconWidth = cell.IconRegion.HasArea() ? cell.IconRegion.Size.X : icon.GetSize().X;
                            width += (cell.IconMaxWidth > 0 ? Math.Min(iconWidth, cell.IconMaxWidth) : iconWidth) + iconSeparation;
                        }
                        if (cell.Mode == TreeItem.TreeCellMode.Check) width += checkWidth + separation;
                        if (cell.Mode == TreeItem.TreeCellMode.Range) width += (cell.Text.Length == 0 ? upDownWidth : selectWidth) + separation;
                    }
                    min = Math.Max(min, (int)width);
                }
            minima[c] = min;
        }
        _columnThemeStamp = themeStamp;
        _columnFont = font;
        return _columnMinima = minima;
    }
    private static float TextWidth(Font? font, string text, int point) =>
        font is null || text.Length == 0 ? 0 : font.GetStringSize(SingleLine(text), fontSize: point).X;
    private static string SingleLine(string text)
    {
        var single = text.Replace('\n', ' ').Replace('\r', ' ');
        return single.Length > 2048 ? single[..2048] : single;
    }
    private readonly record struct Geometry(float[] Widths, float[] RowOffsets, float Step, float Left, float Top, float HeaderHeight,
        float BodyWidth, float BodyHeight, float MaxX, float MaxY)
    {
        public float Header => Top + HeaderHeight;
        public bool ContainsX(float x) => x >= Left && x < Left + BodyWidth;
    }
    private Geometry Measure()
    {
        var projectFont = Tree?.ProjectFont ?? SceneTree.Active?.ProjectFont;
        var layoutStamp = LayoutStamp(this);
        if (_geometry is { } cached && _geometrySize == Size && _layoutStamp == layoutStamp &&
            _geometryThemeStamp == Godot.Theme.VisualRevision && _geometryCaptionFont == CaptionFont && _geometryProjectFont == projectFont)
            return cached;
        _geometrySize = Size; _layoutStamp = layoutStamp; _geometryThemeStamp = Godot.Theme.VisualRevision;
        _geometryCaptionFont = CaptionFont; _geometryProjectFont = projectFont;
        var font = FindThemeFont();
        float fontHeight = MathF.Ceiling(font?.GetHeight(FontSize) ?? FontSize);
        // Tree separates the minimum content area from the padding above and below a row.
        float rowPadding = 2 * Math.Max(0, FindThemeConstant("v_separation") ?? 4);
        float step = Math.Max(1, fontHeight + rowPadding), header = Header;
        var style = FindStyleBox("panel");
        var panel = new Rect2(style?.GetOffset() ?? Vector2.Zero, (Size - (style?.GetMinimumSize() ?? Vector2.Zero)).Max(Vector2.Zero));
        var bars = ScrollbarLayout.Bounds(this, panel);
        float Width(float bar) => Math.Max(0, Math.Min(panel.End.X, bars.End.X - bar) - panel.Position.X);
        float Height(float bar) => Math.Max(0, Math.Min(panel.End.Y, bars.End.Y - bar) - panel.Position.Y - header);
        float width = Width(0), height = Height(0);
        var items = Rows();
        var offsets = new float[items.Count + 1];
        for (int i = 0; i < items.Count; i++)
            offsets[i + 1] = offsets[i] + Math.Max(step, items[i].Item.CustomMinimumHeight + rowPadding);
        float rows = offsets[^1];
        var minima = ColumnMinima(font);
        var widths = new float[Columns]; long min = 0, total = 0;
        for (int i = 0; i < widths.Length; i++) { var col = At(i); min += minima[i]; if (col.Expand) total += col.Ratio; }
        // Scrollbars can make the other axis overflow.
        float vw = Math.Min(bars.Size.X, _vScroll.Thickness), hh = Math.Min(bars.Size.Y, _hScroll.Thickness);
        bool sy = rows > height, sx = _horizontal && min > Width(sy ? vw : 0);
        sy |= rows > Height(sx ? hh : 0);
        sx |= _horizontal && min > Width(sy ? vw : 0);
        float bodyW = Width(sy ? vw : 0), bodyH = Height(sx ? hh : 0);
        // Use the same integer boundaries for drawing, hit testing and GetColumnWidth.
        long extra = (long)bodyW - min;
        for (int i = 0; i < widths.Length; i++)
        {
            var c = At(i);
            widths[i] = minima[i] + (c.Expand && extra >= total ? extra * c.Ratio / total : 0);
        }
        float maxX = sx ? MathF.Max(0, min - bodyW) : 0, maxY = MathF.Max(0, rows - bodyH);
        _scrollX = Math.Clamp(_scrollX, 0, maxX); _scrollY = Math.Clamp(_scrollY, 0, maxY);
        var measured = new Geometry(widths, offsets, step, panel.Position.X, panel.Position.Y, header, bodyW, bodyH, maxX, maxY);
        _geometry = measured;
        _hScroll.Place(new(bars.Position.X, bars.End.Y - hh, Math.Max(0, bars.Size.X - (sy ? vw : 0)), hh));
        _vScroll.Place(new(bars.End.X - vw, bars.Position.Y, vw, Math.Max(0, bars.Size.Y - (sx ? hh : 0))));
        SyncScrollBars(measured);
        return measured;
    }
    public int GetColumnWidth(int column) => (int)Measure().Widths[column];
    private void SyncScrollBars(Geometry g)
    {
        Sync(_hScroll, g.BodyWidth, g.MaxX, _scrollX);
        Sync(_vScroll, g.BodyHeight, g.MaxY, _scrollY);
        static void Sync(ScrollBar bar, float page, float limit, float value)
        {
            bool blocked = bar.IsBlockingSignals();
            bar.SetBlockSignals(true);
            bar.Page = page;
            bar.MaxValue = page + limit;
            bar.SetValueNoSignal(value);
            bar.SetBlockSignals(blocked);
            bar.Visible = limit > 0 && page > 0;
        }
    }
    public Vector2 GetScroll() { Measure(); return new(_scrollX, _scrollY); }
    public Rid GetCustomDrawingCanvasItem() => GetCanvasItem();
    public TreeItem? GetItemAtPosition(Vector2 position)
    {
        var g = Measure(); int row = RowAtPoint(g, position);
        return row >= 0 && ColumnAtPoint(g, position.X) >= 0 ? Rows()[row].Item : null;
    }
    public override string _GetTooltip(Vector2 atPosition)
    {
        var g = Measure(); int row = RowAtPoint(g, atPosition), column = ColumnAtPoint(g, atPosition.X);
        if (row < 0 || column < 0 || Rows()[row].Item.GetCell(column) is not { } cell) return base._GetTooltip(atPosition);
        if (cell.Tooltip.Length > 0) return cell.Tooltip;
        if (AutoTooltip && (cell.Font ?? FindThemeFont()) is { } font && cell.Text.Length is > 0 and <= 2048 &&
            font.GetStringSize(cell.Text, fontSize: cell.FontSize > 0 ? cell.FontSize : FontSize).X > g.Widths[column] - 10)
            return cell.Text;
        return base._GetTooltip(atPosition);
    }
    private int RowAtPoint(Geometry g, Vector2 p) => !g.ContainsX(p.X) || p.Y < g.Header || p.Y >= g.Header + g.BodyHeight ?
        -1 : RowAtOffset(g, p.Y - g.Header + _scrollY);
    private static int RowAtOffset(Geometry g, float y)
    {
        int i = Array.BinarySearch(g.RowOffsets, y);
        if (i < 0) i = ~i - 1;
        return i >= 0 && i < g.RowOffsets.Length - 1 ? i : -1;
    }
    public Rect2 GetItemAreaRect(TreeItem item, int column = -1, int buttonIndex = -1)
    {
        var g = Measure(); int row = RowIndex(item);
        if (row < 0 || column >= Columns) return default;
        float x = g.Left - _scrollX, width = g.Widths.Sum();
        if (column >= 0) { for (int i = 0; i < column; i++) x += g.Widths[i]; width = g.Widths[column]; }
        return new(x, g.Header + g.RowOffsets[row] - _scrollY, width, g.RowOffsets[row + 1] - g.RowOffsets[row]);
    }
    public void ScrollToItem(TreeItem item, bool centerOnItem = false)
    {
        int row = RowIndex(item);
        if (row < 0) return;
        var g = Measure(); float y = g.RowOffsets[row], end = g.RowOffsets[row + 1];
        _scrollY = Math.Clamp(centerOnItem ? (y + end - g.BodyHeight) / 2 :
            y < _scrollY ? y : end > _scrollY + g.BodyHeight ? end - g.BodyHeight : _scrollY, 0, g.MaxY);
        _vScroll.SetValueNoSignal(_scrollY);
        QueueRedraw();
    }
    public void EnsureCursorIsVisible()
    {
        if (_selected is not { } item || RowIndex(item) < 0) return;
        ScrollToItem(item);
        int column = _selectedColumn;
        if ((uint)column >= (uint)Columns) return;
        var g = Measure();
        float left = 0;
        for (int i = 0; i < column; i++) left += g.Widths[i];
        float right = left + g.Widths[column];
        _scrollX = Math.Clamp(left < _scrollX ? left : right > _scrollX + g.BodyWidth ?
            Math.Min(left, right - g.BodyWidth) : _scrollX, 0, g.MaxX);
        _hScroll.SetValueNoSignal(_scrollX);
        QueueRedraw();
    }
    private static int ColAt(Geometry g, float x)
    {
        if (x < 0) return -1;
        for (int i = 0; i < g.Widths.Length; i++) { if (x < g.Widths[i]) return i; x -= g.Widths[i]; }
        return -1;
    }
    internal override Vector2 Intrinsic
    {
        get
        {
            float width = _vScroll.Thickness;
            if (!ScrollHorizontalEnabled)
                foreach (int minimum in ColumnMinima(FindThemeFont())) width += minimum;
            return new Vector2(width, Header + (ScrollHorizontalEnabled ? _hScroll.Thickness : 0)) + (FindStyleBox("panel")?.GetMinimumSize() ?? default);
        }
    }
}
