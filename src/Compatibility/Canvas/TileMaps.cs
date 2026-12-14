namespace Godot;

public record struct Vector2I(int X,int Y)
{
    public static Vector2I Zero=>default;
    public static Vector2I One=>new(1,1);
    public static Vector2I Up=>new(0,-1);
    public static Vector2I Down=>new(0,1);
    public static Vector2I Left=>new(-1,0);
    public static Vector2I Right=>new(1,0);
    public static implicit operator Vector2(Vector2I point)=>new(point.X,point.Y);
    public Vector2I Min(Vector2I other)=>new(Math.Min(X,other.X),Math.Min(Y,other.Y));
    public static Vector2I operator +(Vector2I a,Vector2I b)=>new(a.X+b.X,a.Y+b.Y);
    public static Vector2I operator -(Vector2I a,Vector2I b)=>new(a.X-b.X,a.Y-b.Y);
    public static Vector2I operator *(Vector2I a,int s)=>new(a.X*s,a.Y*s);
    public static Vector2I operator *(int s,Vector2I a)=>a*s;
    public static Vector2I operator /(Vector2I a,int d)=>new(a.X/d,a.Y/d);
    public Vector2I Max(Vector2I n)=>new(Math.Max(X,n.X),Math.Max(Y,n.Y));
    public Vector2I Clamp(Vector2I lo,Vector2I hi)=>new(Math.Max(lo.X,Math.Min(X,hi.X)),Math.Max(lo.Y,Math.Min(Y,hi.Y)));
}

public class TileMapLayer : Node2D
{
    public bool Enabled {get;set;}=true;
    internal const int FlipH=4096,FlipV=8192,Transpose=16384;
    private const int TransformMask=FlipH|FlipV|Transpose;
    internal const int ChunkSide=16;
    // Packed scene instances share the authored grid. A null override is an erased
    // authored tile; editing a single cell never clones the map.
    private IReadOnlyDictionary<Vector2I,Cell>? _authored;
    private Dictionary<Vector2I,Cell?>? _changes;
    private int _usedCellCount;
    private IReadOnlySet<Cell>? _definitions;
    private Vector2I _size;
    internal readonly HashSet<Vector2I> DirtyChunks=new();
    public readonly record struct Cell(int Source,Vector2I Atlas,int Alternate);
    internal static Cell Untransformed(Cell cell)=>cell with {Alternate=cell.Alternate&~TransformMask};
    private static int Chunk(int cell)=>cell>=0?cell/ChunkSide:(cell+1)/ChunkSide-1;
    internal static Vector2I ChunkAt(Vector2I cell)=>new(Chunk(cell.X),Chunk(cell.Y));
    internal bool TryGetCell(Vector2I point,out Cell cell)
    {
        if(_changes is {} changes&&changes.TryGetValue(point,out var change))
        {
            cell=change.GetValueOrDefault();
            return change.HasValue;
        }
        cell=default;
        return _authored is {} authored&&authored.TryGetValue(point,out cell);
    }

    internal void Bind(Vector2I size,IReadOnlyDictionary<Vector2I,Cell> cells,IReadOnlySet<Cell> definitions)
    {
        _size=size;_authored=cells;_changes=null;_usedCellCount=cells.Count;_definitions=definitions;
    }

    internal bool MatchesAuthoredChunk(Vector2I key,IReadOnlyDictionary<Vector2I,Cell> authored)
    {
        bool bound=ReferenceEquals(_authored,authored);
        if(bound&&_changes is not {Count:>0})return true;
        int x=key.X*ChunkSide,y=key.Y*ChunkSide;
        for(int row=0;row<ChunkSide;row++)
        for(int column=0;column<ChunkSide;column++)
        {
            var pos=new Vector2I(x+column,y+row);
            if(bound)
            {
                if(_changes!.ContainsKey(pos))return false;
            }
            // Clear drops the authored binding. Compare the rebuilt cells, not just its edits.
            else if(TryGetCell(pos,out var cell)!=authored.TryGetValue(pos,out var original)||cell!=original)
                return false;
        }
        return true;
    }

    public void SetCell(Vector2I coords,int sourceId=-1,Vector2I? atlasCoords=null,int alternativeTile=0)
    {
        var atlas=atlasCoords??new Vector2I(-1,-1);
        if(sourceId==-1||atlas==new Vector2I(-1,-1)||alternativeTile==-1)
        {
            EraseCell(coords);return;
        }
        if(coords.X is <short.MinValue or >short.MaxValue||coords.Y is <short.MinValue or >short.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(coords),"TileMapLayer coordinates must fit in signed 16 bits.");
        if((alternativeTile&Transpose)!=0&&_size.X!=_size.Y)
            throw new NotSupportedException("Transposed atlas tiles require square cells.");
        var cell=new Cell(sourceId,atlas,alternativeTile);
        if(_definitions is null||!(_definitions.Contains(cell)||_definitions.Contains(Untransformed(cell))))
            throw new NotSupportedException($"Tile {sourceId}/{atlas}/{alternativeTile} is not in the exported atlas for this layer.");
        bool occupied=TryGetCell(coords,out var current);
        if(occupied&&current==cell)return;
        if(_authored is {} authored&&authored.TryGetValue(coords,out var original)&&original==cell)
            _changes?.Remove(coords);
        else
            (_changes??=new())[coords]=cell;
        if(!occupied)_usedCellCount++;
        DirtyChunks.Add(ChunkAt(coords));
    }

    public void EraseCell(Vector2I coords)
    {
        if(!TryGetCell(coords,out _))return;
        if(_authored?.ContainsKey(coords)==true)
            (_changes??=new())[coords]=null;
        else
            _changes?.Remove(coords);
        _usedCellCount--;
        DirtyChunks.Add(ChunkAt(coords));
    }

    public void Clear()
    {
        if(_usedCellCount!=0)
            foreach(var coords in UsedCells())DirtyChunks.Add(ChunkAt(coords));
        _authored=null;_changes=null;_usedCellCount=0;
    }

    private IEnumerable<Vector2I> UsedCells()
    {
        if(_authored is {} authored)
            foreach(var point in authored.Keys)
                if(_changes is null||!_changes.TryGetValue(point,out var change)||change.HasValue)
                    yield return point;
        if(_changes is {} changes)
            foreach(var (point,cell) in changes)
                if(cell.HasValue&&_authored?.ContainsKey(point)!=true)
                    yield return point;
    }

    public IReadOnlyList<Vector2I> GetUsedCells()
    {
        if(_usedCellCount==0)return [];
        var points=new Vector2I[_usedCellCount];
        int i=0;
        foreach(var point in UsedCells())points[i++]=point;
        return points;
    }
    public int GetCellSourceId(Vector2I point)=>TryGetCell(point,out var c)?c.Source:-1;
    public Vector2I GetCellAtlasCoords(Vector2I point)=>TryGetCell(point,out var c)?c.Atlas:new(-1,-1);
    public int GetCellAlternativeTile(Vector2I point)=>TryGetCell(point,out var c)?c.Alternate:-1;
    public Vector2 MapToLocal(Vector2I cell)=>new((cell.X+.5f)*_size.X,(cell.Y+.5f)*_size.Y);
    public Vector2I LocalToMap(Vector2 position)=>_size.X>0&&_size.Y>0?
        new((int)MathF.Floor(position.X/_size.X),(int)MathF.Floor(position.Y/_size.Y)):default;
}
