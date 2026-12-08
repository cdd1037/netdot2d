using Godot;

namespace Demo;

public partial class UiTreeExportProbe:Control
{
    public override void _Ready()
    {
        var tree=GetNode<Tree>("Roster");
        GD.Print($"TREEPACK columns={tree.Columns} hide={tree.HideRoot} headings={tree.ColumnTitlesVisible} mode={tree.SelectMode}");
        tree.SetColumnTitle(0,"Name");
        tree.SetColumnTitle(1,"Count");
        var root=tree.CreateItem();
        var child=tree.CreateItem(root);
        child.SetText(0,"Guard");
        child.SetText(1,"12");
        var rect=tree.GetRect();
        GD.Print(FormattableString.Invariant($"TREEPACK geometry={rect.Position.X:0},{rect.Position.Y:0}:{rect.Size.X:0},{rect.Size.Y:0} row={child.GetText(0)}:{child.GetText(1)}"));
    }
}
