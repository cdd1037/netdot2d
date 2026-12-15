namespace Godot;

public partial class Tree
{
    public TreeItem? GetSelected() => _selected;
    public int GetSelectedColumn() => _selectedColumn;
    public TreeItem? GetNextSelected(TreeItem? from)
    {
        if (from is not null && !Owns(from)) return null;
        if (_mode == SelectModeEnum.Multi ? _multiSelection.Count == 0 : _selected is null) return null;
        for (var next = from is null ? _root : NextItem(from); next is not null; next = NextItem(next))
        {
            if (_mode != SelectModeEnum.Multi && next != _selected) continue;
            for (int column = 0; column < Columns; column++)
                if (IsCellSelected(next, column)) return next;
        }
        return null;
    }
    private static TreeItem? NextItem(TreeItem item)
    {
        if (item.GetFirstChild() is { } child) return child;
        while (item.GetParent() is { } parent)
        {
            var siblings = parent.Children;
            if (item.SiblingIndex + 1 < siblings.Count) return siblings[item.SiblingIndex + 1];
            item = parent;
        }
        return null;
    }
    public void DeselectAll()
    {
        _multiSelection.Clear(); _selected = _shiftAnchor = _deferredSelection = null; _selectedColumn = -1; QueueRedraw();
    }
    private bool Owns(TreeItem item) => item.Current && item.Owner == this;
    internal bool IsCellSelected(TreeItem item, int column) => Owns(item) && item.IsSelectable(column) &&
        (_mode == SelectModeEnum.Multi ? _multiSelection.Contains((item, column)) :
        _selected == item && (_mode == SelectModeEnum.Row || _selectedColumn == column));
    private void SetCursor(TreeItem item, int column)
    {
        if (_mode != SelectModeEnum.Multi || !Owns(item) || (uint)column >= (uint)Columns) return;
        _selected = item; _selectedColumn = column; QueueRedraw();
    }
    internal void DeselectCell(TreeItem item, int column)
    {
        if (!Owns(item) || (uint)column >= (uint)Columns) return;
        if (_mode == SelectModeEnum.Multi)
        { _multiSelection.Remove((item, column)); SetCursor(item, column); }
        else if (_selected == item && (_mode == SelectModeEnum.Row || _selectedColumn == column)) DeselectAll();
    }
    public void SetSelected(TreeItem item, int column)
    {
        if (_mode != SelectModeEnum.Multi) SelectCell(item, column);
        else if (Owns(item) && item.IsSelectable(column)) MultiSelectOnly(item, column);
    }
    internal void SelectCell(TreeItem item, int column, bool setAsCursor = true)
    {
        if (!Owns(item) || !item.IsSelectable(column)) return;
        if (_mode == SelectModeEnum.Multi)
        {
            _multiSelection.Add((item, column));
            if (setAsCursor) SetCursor(item, column); else QueueRedraw();
            return;
        }
        if (_selected == item && (_mode == SelectModeEnum.Row || _selectedColumn == column)) return;
        _selected = item; _selectedColumn = column; QueueRedraw();
        if (_mode == SelectModeEnum.Row) ItemSelected?.Invoke(); else CellSelected?.Invoke();
    }
    private void ChangeMultiSelection(TreeItem item, int column, bool selected)
    {
        bool changed = selected ? _multiSelection.Add((item, column)) : _multiSelection.Remove((item, column));
        if (changed) MultiSelected?.Invoke(item, column, selected);
    }
    private bool HasMultipleSelectedCells()
    {
        int count = 0;
        foreach (var (item, column) in _multiSelection)
            if (item.IsSelectable(column) && ++count == 2) return true;
        return false;
    }

    private void MultiSelectOnly(TreeItem item, int column)
    {
        // Godot emits cell/multi events in depth-first cell order for exclusive selection.
        for (var node = _root; node is not null; node = NextItem(node))
        {
            if (!node.Visible || !AncestorsVisible(node)) continue;
            for (int c = 0; c < Columns; c++)
            {
                if (!node.IsSelectable(c)) continue;
                if (node == item && c == column)
                {
                    bool changed = !_multiSelection.Contains((item, column));
                    if (changed) _multiSelection.Add((item, column));
                    if (changed || _selected != item || _selectedColumn != column)
                    { SetCursor(item, column); CellSelected?.Invoke(); }
                    if (changed) MultiSelected?.Invoke(item, column, true);
                }
                else ChangeMultiSelection(node, c, false);
            }
        }
        QueueRedraw();
    }
    private static bool AncestorsVisible(TreeItem item)
    {
        for (var p = item.GetParent(); p is not null; p = p.GetParent()) if (!p.Visible) return false;
        return true;
    }
    private void MoveMultiCursor(TreeItem item, int column)
    {
        _selected = item; _selectedColumn = column;
        ScrollToItem(item); CellSelected?.Invoke(); QueueRedraw();
    }
}
