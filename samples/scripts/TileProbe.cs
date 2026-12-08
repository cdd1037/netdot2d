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

        var dynamicLayer=GetNode<TileMapLayer>("World/Dynamic");
        var oldCell=new Vector2I(-1,0);
        map.SetCell(oldCell,3,new Vector2I(1,1));
        map.EraseCell(new Vector2I(0,0));
        map.SetCell(new Vector2I(1,0));
        var edited=map.GetCellAtlasCoords(oldCell);
        GD.Print($"TILE edit={map.GetCellSourceId(oldCell)} uv={edited.X},{edited.Y} erased={map.GetCellSourceId(Vector2I.Zero)},{map.GetCellSourceId(new(1,0))}");
        overlay.Clear();
        GD.Print($"TILE cleared={overlay.GetUsedCells().Count}");
        var newCell=new Vector2I(-4,2);
        dynamicLayer.SetCell(newCell,0,new Vector2I(1,1),4096);
        dynamicLayer.SetCell(new Vector2I(16,2),3,new Vector2I(0,1));
        GD.Print($"TILE empty-layer={dynamicLayer.GetUsedCells().Count} flip={dynamicLayer.GetCellAlternativeTile(newCell)}");
    }
}
