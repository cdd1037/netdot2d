namespace Godot;

public partial class Tree
{
    private int _hoveredHeader = -1, _pressedHeader = -1;
    private Vector2? _hoverPosition;

    private static bool Command(InputEventWithModifiers input) => OperatingSystem.IsMacOS() ? input.MetaPressed : input.CtrlPressed;

    private void Toggle(TreeItem item)
    {
        if (item.GetChildCount() == 0) return;
        item.Collapsed = !item.Collapsed; ItemCollapsed?.Invoke(item);
    }
    private int ColumnAtPoint(Geometry g, float x) => g.ContainsX(x) ? ColAt(g, x - g.Left + _scrollX) : -1;
    private int HeaderAt(Geometry g, Vector2 p) => p.Y >= g.Top && p.Y < g.Header ? ColumnAtPoint(g, p.X) : -1;
    public override void _GuiInput(InputEvent input)
    {
        var g = Measure();
        if (input is InputEventMouse mouse)
        {
            int hovered = HeaderAt(g, mouse.Position);
            bool rowChanged = _hoverPosition is not { } previous || RowAtPoint(g, previous) != RowAtPoint(g, mouse.Position) ||
                (_mode != SelectModeEnum.Row && ColumnAtPoint(g, previous.X) != ColumnAtPoint(g, mouse.Position.X));
            _hoverPosition = mouse.Position;
            if (rowChanged || _hoveredHeader != hovered) { _hoveredHeader = hovered; QueueRedraw(); }
        }
        if (input is InputEventKey { Pressed: false, Keycode: Key.Shift }) _shiftAnchor = null;
        if (input is InputEventMouseButton b)
        {
            if (!b.Pressed)
            {
                if (b.ButtonIndex is MouseButton.Left or MouseButton.Right)
                {
                    if (_pressedHeader >= 0) { _pressedHeader = -1; QueueRedraw(); }
                    int column = HeaderAt(g, b.Position);
                    if (column >= 0) { ColumnTitleClicked?.Invoke(column, (long)b.ButtonIndex); AcceptEvent(); }
                }
                if (b.ButtonIndex == MouseButton.Left)
                {
                    if (_deferredSelection is { } deferred)
                    { _deferredSelection = null; SetSelected(deferred, _deferredColumn); AcceptEvent(); }
                }
                return;
            }
            if (b.ButtonIndex is MouseButton.WheelDown or MouseButton.WheelUp)
            {
                float old = _scrollY;
                _scrollY = Math.Clamp(_scrollY + (b.ButtonIndex == MouseButton.WheelDown ? 1 : -1) * 3 * g.Step * (float)b.Factor, 0, g.MaxY);
                if (_scrollY != old) { _vScroll.SetValueNoSignal(_scrollY); QueueRedraw(); AcceptEvent(); }
                return;
            }
            if (b.ButtonIndex is not (MouseButton.Left or MouseButton.Right)) return;
            var p = b.Position;
            if (p.Y >= g.Top && p.Y < g.Header && g.ContainsX(p.X))
            {
                _pressedHeader = HeaderAt(g, p);
                QueueRedraw();
                if (_pressedHeader >= 0) AcceptEvent();
                return;
            }
            if (_pressedHeader >= 0) { _pressedHeader = -1; QueueRedraw(); }
            if (b.ButtonIndex == MouseButton.Right)
            {
                int index = RowAtPoint(g, p), column = ColumnAtPoint(g, p.X);
                if (AllowRmbSelect && index >= 0 && column >= 0)
                { SelectCell(Rows()[index].Item, column); AcceptEvent(); }
                return;
            }
            if (p.Y < g.Header) return;
            var rows = Rows(); int row = RowAtPoint(g, p), col = ColumnAtPoint(g, p.X);
            if ((uint)row >= (uint)rows.Count || col < 0)
            {
                if (_mode != SelectModeEnum.Multi) { DeselectAll(); NothingSelected?.Invoke(); }
                else if (!b.ShiftPressed && !Command(b)) NothingSelected?.Invoke();
                return;
            }
            var item = rows[row]; float x = p.X - g.Left + _scrollX;
            float indent = ItemMargin;
            if (!_hideFolding && col == 0 && item.Item.GetChildCount() > 0 && x >= item.Depth * indent && x < (item.Depth + 1) * indent)
                Toggle(item.Item);
            else if (_mode == SelectModeEnum.Multi)
            {
                if (b.DoubleClick) ItemActivated?.Invoke();
                else if (item.Item.IsSelectable(col))
                {
                    if (Command(b))
                    {
                        SetCursor(item.Item, col);
                        ChangeMultiSelection(item.Item, col, !item.Item.IsSelected(col));
                    }
                    else if (b.ShiftPressed && _selected is { } anchor && anchor != item.Item)
                        ClickRange(item.Item, anchor);
                    else if (item.Item.IsSelected(col) && HasMultipleSelectedCells())
                    { _deferredSelection = item.Item; _deferredColumn = col; }
                    else MultiSelectOnly(item.Item, col);
                }
            }
            else
            {
                bool same = _selected == item.Item && (_mode == SelectModeEnum.Row || _selectedColumn == col);
                SelectCell(item.Item, col);
                if (b.DoubleClick && same) ItemActivated?.Invoke();
            }
            AcceptEvent(); return;
        }
        if (input is InputEventKey { Pressed: true } key && EditKey(key)) AcceptEvent();
    }
    private void ClickRange(TreeItem item, TreeItem anchor)
    {
        // Mouse ranges add all selectable columns in the inclusive visible row range.
        bool inRange = false;
        for (var node = _root; node is not null; node = NextItem(node))
        {
            if (!node.Visible || !AncestorsVisible(node)) continue;
            bool edge = node == item || node == anchor;
            if (edge) inRange = !inRange;
            bool collapsedAncestor = false;
            for (var p = node.GetParent(); p is not null; p = p.GetParent())
                if (p.Collapsed) { collapsedAncestor = true; break; }
            if (inRange || edge || collapsedAncestor)
                for (int c = 0; c < Columns; c++) if (node.IsSelectable(c)) ChangeMultiSelection(node, c, !collapsedAncestor);
        }
        QueueRedraw();
    }
    private bool EditKey(InputEventKey key)
    {
        if (key.CtrlPressed || key.AltPressed || key.MetaPressed) return false;
        if (_mode == SelectModeEnum.Multi) return EditMultiKey(key);

        var rows = Rows(); if (rows.Count == 0) return false;
        int row = RowIndex(_selected), col = Math.Max(0, _selectedColumn);
        if (key.Keycode is Key.Enter or Key.KpEnter)
        { if (_selected is null) return false; ItemActivated?.Invoke(); return true; }
        if (key.Keycode is Key.Left or Key.Right)
        {
            bool right = key.Keycode == Key.Right;
            if (row < 0) return false;
            var item = rows[row].Item;
            if (_mode == SelectModeEnum.Row)
            {
                if (item.GetChildCount() > 0 && item.Collapsed == right) Toggle(item);
                else if (!right && item.GetParent() is { } parent && RowIndex(parent) >= 0)
                { SelectCell(parent, col); ScrollToItem(parent); }
            }
            else for (int c = col + (right ? 1 : -1); c >= 0 && c < Columns; c += right ? 1 : -1)
                if (item.IsSelectable(c)) { SelectCell(item, c); break; }
            return true;
        }
        if (key.Keycode is not (Key.Up or Key.Down or Key.Home or Key.End or Key.Pageup or Key.Pagedown)) return false;
        bool back = key.Keycode is Key.Up or Key.End or Key.Pageup; int step = back ? -1 : 1;
        int jump = key.Keycode is Key.Pageup or Key.Pagedown ? Math.Max(1, (int)(Size.Y / Measure().Step) - 1) : 1;
        int target = key.Keycode switch { Key.Home => 0, Key.End => rows.Count - 1, _ when row < 0 => back ? rows.Count - 1 : 0, _ => Math.Clamp(row + step * jump, 0, rows.Count - 1) };
        for (; target >= 0 && target < rows.Count; target += step)
        {
            var item = rows[target].Item;
            if (!item.IsSelectable(col)) continue;
            SelectCell(item, col); ScrollToItem(item); break;
        }
        return true;
    }

    private bool EditMultiKey(InputEventKey key)
    {
        var rows = Rows();
        if (rows.Count == 0) return false;
        int row = RowIndex(_selected), col = Math.Max(0, _selectedColumn);
        if (!key.ShiftPressed) _shiftAnchor = null;
        if (key.Keycode is Key.Enter or Key.KpEnter)
        { if (_selected is null) return false; ItemActivated?.Invoke(); return true; }
        if (key.Keycode == Key.Space)
        {
            if (_selected is { } item && item.IsSelectable(_selectedColumn))
                ChangeMultiSelection(item, _selectedColumn, !item.IsSelected(_selectedColumn));
            QueueRedraw(); return true;
        }
        if (key.Keycode is Key.Left or Key.Right)
        {
            if (row < 0) return false;
            var item = rows[row].Item; bool right = key.Keycode == Key.Right;
            if (key.ShiftPressed)
            {
                for (var node = item; node is not null; node = NextItem(node))
                {
                    bool beneath = false;
                    for (var p = node.GetParent(); p is not null; p = p.GetParent()) if (p == item) { beneath = true; break; }
                    if (node != item && !beneath) break;
                    if (node.GetChildCount() > 0 && node.Collapsed == right) Toggle(node);
                }
                return true;
            }
            int nextCol = col + (right ? 1 : -1);
            if (nextCol >= 0 && nextCol < Columns) { MoveMultiCursor(item, nextCol); return true; }
            if (item.GetChildCount() > 0 && item.Collapsed == right) { Toggle(item); return true; }
            if (!right && Columns == 1)
            {
                if (item.GetParent() is { } parent && RowIndex(parent) >= 0 && parent.IsSelectable(col))
                { MultiSelectOnly(parent, col); ScrollToItem(parent); }
                return true;
            }
            int nextRow = row + (right ? 1 : -1);
            if (nextRow >= 0 && nextRow < rows.Count) MoveMultiCursor(rows[nextRow].Item, right ? 0 : Columns - 1);
            return true;
        }
        if (key.Keycode is not (Key.Up or Key.Down or Key.Home or Key.End or Key.Pageup or Key.Pagedown)) return false;
        int target = key.Keycode switch
        {
            Key.Home => 0,
            Key.End => rows.Count - 1,
            Key.Pageup when row >= 0 => Math.Max(0, row - 10),
            Key.Pagedown when row >= 0 => Math.Min(rows.Count - 1, row + 10),
            Key.Up => row < 0 ? rows.Count - 1 : Math.Max(0, row - 1),
            Key.Down => row < 0 ? 0 : Math.Min(rows.Count - 1, row + 1),
            _ => row
        };
        if (target < 0) return true;
        if (key.ShiftPressed && row >= 0 && key.Keycode is Key.Up or Key.Down)
        {
            _shiftAnchor ??= _selected;
            int anchor = RowIndex(_shiftAnchor);
            if (anchor < 0) anchor = row;
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Item.IsSelectable(col))
                    ChangeMultiSelection(rows[i].Item, col, i >= Math.Min(anchor, target) && i <= Math.Max(anchor, target));
            SetCursor(rows[target].Item, col); ScrollToItem(rows[target].Item);
        }
        else if (target != row)
        {
            // Home/End can place the Godot cursor before any column is established.
            int targetColumn = key.Keycode is Key.Home or Key.End ? _selectedColumn : col;
            MoveMultiCursor(rows[target].Item, targetColumn);
        }
        return true;
    }
}
