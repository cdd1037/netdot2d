using Godot;

namespace Demo;

public partial class TileProbe : Node2D
{
    public override void _Ready()
    {
        var map=GetNode<TileMapLayer>("World/Base");
        var overlay=GetNode<TileMapLayer>("World/Overlay");
        var view=GetNode<Camera2D>("World/View");
        var p=new Vector2I(-1,0);
        var local=map.MapToLocal(p);
        var mapped=map.LocalToMap(new Vector2(-.25f,7.75f));
        var uv=map.GetCellAtlasCoords(p);
        GD.Print($"TILE used={map.GetUsedCells().Count} id={map.GetCellSourceId(p)} uv={uv.X},{uv.Y} alt={map.GetCellAlternativeTile(p)}");
        GD.Print($"TILE negative={mapped.X},{mapped.Y} local={local.X},{local.Y} empty={map.GetCellSourceId(new(30000,30000))}");
        GD.Print($"TILE overlay enabled={overlay.Enabled} visible={overlay.Visible}");
        overlay.Enabled=true;
        view.Position+=new Vector2(16,8);
        view.ForceUpdateScroll();
        var center=view.GetScreenCenterPosition();
        GD.Print($"TILE center={center.X},{center.Y}");
    }
}
