namespace Godot;

public readonly record struct Vector2I(int X,int Y);

public class TileMapLayer : Node2D
{
    public bool Enabled {get;set;}=true;
    public bool Visible {get;set;}=true;
    private IReadOnlyDictionary<Vector2I,Cell> _cells=new Dictionary<Vector2I,Cell>();
    private Vector2I _size;
    public readonly record struct Cell(int Source,Vector2I Atlas,int Alternate);
    public void Bind(Vector2I tileSize,IReadOnlyDictionary<Vector2I,Cell> cells)
    {
        _size=tileSize;_cells=cells;
    }
    public IReadOnlyList<Vector2I> GetUsedCells()=>_cells.Keys.ToArray();
    public int GetCellSourceId(Vector2I point)=>_cells.TryGetValue(point,out var c)?c.Source:-1;
    public Vector2I GetCellAtlasCoords(Vector2I point)=>_cells.TryGetValue(point,out var c)?c.Atlas:new(-1,-1);
    public int GetCellAlternativeTile(Vector2I point)=>_cells.TryGetValue(point,out var c)?c.Alternate:-1;
    public Vector2 MapToLocal(Vector2I cell)=>new((cell.X+.5f)*_size.X,(cell.Y+.5f)*_size.Y);
    public Vector2I LocalToMap(Vector2 position)=>_size.X>0&&_size.Y>0?
        new((int)MathF.Floor(position.X/_size.X),(int)MathF.Floor(position.Y/_size.Y)):default;
}
