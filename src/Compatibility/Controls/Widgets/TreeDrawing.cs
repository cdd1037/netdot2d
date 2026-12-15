namespace Godot;

public partial class Tree
{
    internal override void DrawBuiltIn()
    {
        var g = Measure(); var box = new Rect2(Vector2.Zero, Size);
        if (FindStyleBox("panel") is { } bg) DrawStyleBox(bg, box); else DrawRect(box, new Color(.096f, .11f, .135f));
        var font = FindThemeFont(); int point = FontSize;
        int rowsStart = DrawCommandCount;
        var rows = Rows();
        float itemMargin = ItemMargin, separation = HorizontalSeparation;
        float innerLeft = Math.Max(0, FindThemeConstant("inner_item_margin_left") ?? 0);
        float innerRight = Math.Max(0, FindThemeConstant("inner_item_margin_right") ?? 0);
        float innerTop = Math.Max(0, FindThemeConstant("inner_item_margin_top") ?? 0);
        float innerBottom = Math.Max(0, FindThemeConstant("inner_item_margin_bottom") ?? 0);
        int first = Math.Max(0, RowAtOffset(g, _scrollY));
        int hoverRow = -1, hoverColumn = -1;
        if (_hoverPosition is { } pointer)
        {
            hoverRow = RowAtPoint(g, pointer);
            hoverColumn = ColumnAtPoint(g, pointer.X);
            if (hoverColumn < 0) hoverRow = -1;
        }
        bool focused = HasFocus();
        var selectedStyle = (focused ? FindStyleBox("selected_focus") : null) ?? FindStyleBox("selected");
        var hoverSelected = (focused ? FindStyleBox("hovered_selected_focus") : FindStyleBox("hovered_selected")) ?? selectedStyle;
        var hoverStyle = FindStyleBox("hovered");
        var cursorStyle = _mode == SelectModeEnum.Multi ? FindStyleBox(focused ? "cursor" : "cursor_unfocused") : null;
        var selectedInk = GetThemeColor("font_selected_color");
        var defaultInk = GetThemeColor("font_color");
        var hoverInk = FindThemeColor("font_hovered_color") ?? defaultInk;
        var hoverSelectedInk = FindThemeColor("font_hovered_selected_color") ?? selectedInk;
        float rowWidth = g.Widths.Sum();
        for (int i = first; i < rows.Count; i++)
        {
            var (item, depth) = rows[i];
            float height = g.RowOffsets[i + 1] - g.RowOffsets[i];
            float y = g.Header + g.RowOffsets[i] - _scrollY; if (y >= g.Header + g.BodyHeight) break;
            float x = g.Left - _scrollX;
            StyleBox? rowStyle = _mode != SelectModeEnum.Row ? null :
                item == _selected ? (i == hoverRow ? hoverSelected : selectedStyle) : i == hoverRow ? hoverStyle : null;
            if (rowStyle is not null) DrawStyleBox(rowStyle, new(x, y, rowWidth, height));
            for (int c = 0; c < Columns;)
            {
                var cell = item.GetCell(c);
                int end = c + 1;
                float w = g.Widths[c];
                if (cell?.ExpandRight == true)
                {
                    // A spanning cell owns the covered columns, including their background.
                    while (end < Columns && item.GetCell(end) is null or { Mode: TreeItem.TreeCellMode.String, Text.Length: 0, Icon: null })
                        w += g.Widths[end++];
                }
                float indent = c == 0 ? depth * itemMargin + (_hideFolding ? separation : itemMargin) : separation;
                if (cell?.Background is { } tint) DrawRect(new(x, y, w, height), tint, !cell.BackgroundOutline);
                bool selected = item.IsSelected(c), hovered = i == hoverRow && (_mode == SelectModeEnum.Row || hoverColumn >= c && hoverColumn < end);
                if (rowStyle is null)
                {
                    var style = selected ? (hovered ? hoverSelected : selectedStyle) : hovered ? hoverStyle : null;
                    if (style is not null) DrawStyleBox(style, new(x, y, w, height));
                    else if (selected) DrawRect(new(x, y, w, height), FindThemeColor("selection_color") ?? new Color(.23f, .36f, .51f));
                }
                if (!_hideFolding && c == 0 && item.GetChildCount() > 0)
                {
                    if (FindThemeIcon(item.Collapsed ? "arrow_collapsed" : "arrow") is { } fold)
                    {
                        var size = fold.GetSize();
                        if (size.X > 0 && size.Y > 0 && itemMargin > 0)
                        {
                            size *= Math.Min(1, Math.Min(itemMargin / size.X, height / size.Y));
                            DrawTextureRect(fold, new(x + depth * itemMargin + (itemMargin - size.X) / 2, y + (height - size.Y) / 2, size.X, size.Y), false);
                        }
                    }
                    else
                    {
                        float a = x + (depth + 1) * itemMargin - 11, b = y + height / 2;
                        for (int j = 0; j < 4; j++)
                            if (item.Collapsed) DrawRect(new(a + j, b - 3 + j, 1, Math.Max(1, 7 - j * 2)), Colors.White);
                            else DrawRect(new(a + j, b - 2 + j, Math.Max(1, 7 - j * 2), 1), Colors.White);
                    }
                }
                if (cell is not null)
                {
                    float left = x + indent + innerLeft, available = Math.Max(0, w - indent - innerLeft - innerRight);
                    float top = y + innerTop, contentHeight = Math.Max(0, height - innerTop - innerBottom);
                    if (cell.Mode == TreeItem.TreeCellMode.Custom && cell.Draw.TwoArguments is not null)
                        cell.Draw.Call(item, new Rect2(left, top, available, contentHeight));
                    if (cell.Icon is { } icon && available > 0 && contentHeight > 0)
                    {
                        bool region = cell.IconRegion.Size.X > 0 && cell.IconRegion.Size.Y > 0;
                        var source = region ? cell.IconRegion : new Rect2(Vector2.Zero, icon.GetSize());
                        var size = source.Size;
                        if (size.X > 0 && size.Y > 0)
                        {
                            float maxWidth = cell.IconMaxWidth > 0 ? Math.Min(available, cell.IconMaxWidth) : available;
                            size *= Math.Min(1, Math.Min(maxWidth / size.X, contentHeight / size.Y));
                            DrawTextureRectRegion(icon, new(left, top + (contentHeight - size.Y) / 2, size.X, size.Y), source);
                            float advance = size.X + GetThemeConstant("icon_h_separation");
                            left += advance; available -= advance;
                        }
                    }
                    if (cell.Mode != TreeItem.TreeCellMode.Icon)
                        Text(cell.Text, left, top, available, contentHeight, cell.Align,
                            cell.Tint ?? (selected ? (hovered ? hoverSelectedInk : selectedInk) : hovered ? hoverInk : defaultInk), cell.Font, cell.FontSize, cell.Overrun);
                }
                if (_mode == SelectModeEnum.Multi && item == _selected && _selectedColumn >= c && _selectedColumn < end)
                {
                    if (cursorStyle is not null) DrawStyleBox(cursorStyle, new(x, y, w, height));
                    else if (focused) DrawRect(new(x, y, w, height), FindThemeColor("font_color") ?? Colors.White, false, 1);
                }
                x += w; c = end;
            }
        }
        ClipDrawCommandsFrom(rowsStart, new(g.Left, g.Header, g.BodyWidth, g.BodyHeight));
        void Text(string text, float x, float y, float width, float height, HorizontalAlignment align, Color color, Font? custom = null, int size = 0, TextServer.OverrunBehavior overrun = default)
        {
            var face = custom ?? font; int px = size > 0 ? Math.Min(size, 128) : point;
            if (face is null || width < 1 || text.Length == 0 || x >= g.Left + g.BodyWidth || x + width <= g.Left) return;
            var single = CaptionFit.Trim(face, SingleLine(text), px, width, overrun);
            TextOutline.Resolve(this).Draw(this, face, new(x, y + (height - face.GetHeight(px)) / 2 + face.GetAscent(px)), single,
                px, color, Math.Min(8192, width), align == HorizontalAlignment.Fill ? HorizontalAlignment.Left : align);
        }
    }
    internal override void DrawBuiltInOverlay()
    {
        if (HasFocus() && FindStyleBox("focus") is { } focus) DrawStyleBox(focus, new(Vector2.Zero, Size));
        if (!_titles) return;
        var g = Measure();
        int headerStart = DrawCommandCount;
        var normal = HeaderStyle;
        if (normal is null) DrawRect(new(g.Left, g.Top, g.BodyWidth, g.HeaderHeight), new Color(.17f, .20f, .24f));
        var titleFont = HeaderFont;
        int size = HeaderFontSize;
        var titleColor = GetThemeColor("title_button_color");
        float x = g.Left - _scrollX;
        for (int c = 0; c < Columns; c++)
        {
            var col = At(c);
            var style = c == _pressedHeader ? FindStyleBox("title_button_pressed") ?? normal :
                c == _hoveredHeader ? FindStyleBox("title_button_hover") ?? normal : normal;
            if (style is not null) DrawStyleBox(style, new(x, g.Top, g.Widths[c], g.HeaderHeight));
            if (titleFont is not null && col.Title.Length != 0)
            {
                float clip = Math.Min(8192, g.Widths[c] - (style?.GetMinimumSize().X ?? 10));
                if (clip > 0)
                {
                    string title = SingleLine(col.Title);
                    float margin = style?.GetMargin(Side.Left) ?? 5;
                    var textSize = titleFont.GetStringSize(title, width: clip, fontSize: size);
                    float left = col.Align switch
                    {
                        HorizontalAlignment.Left => margin,
                        HorizontalAlignment.Right => g.Widths[c] - margin - textSize.X,
                        _ => (g.Widths[c] - textSize.X) / 2
                    };
                    float baseline = g.Top + MathF.Truncate((g.HeaderHeight - textSize.Y) / 2) + titleFont.GetAscent(size);
                    var at = new Vector2(x + left, baseline);
                    TextOutline.Resolve(this).DrawOutline(this, titleFont, at, title, size, clip, subpixel: true);
                    DrawSubpixelString(titleFont, at, title, clip, size, titleColor);
                }
            }
            x += g.Widths[c];
            if (style is null) DrawRect(new(x - 1, g.Top, 1, g.HeaderHeight), new Color(.25f, .29f, .35f));
        }
        ClipDrawCommandsFrom(headerStart, new(g.Left, g.Top, g.BodyWidth, g.HeaderHeight));
    }
}
