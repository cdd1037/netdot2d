using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed record TileMesh(nint Buffer,TileChunk[] Chunks,IReadOnlyDictionary<Vector2I,TileMapLayer.Cell> Cells);
internal readonly record struct TileChunk(nint Texture,int First,int Count,Vector2 Min,Vector2 Max);

internal sealed unsafe partial class Assets
{
    private readonly Dictionary<TileMapRecord,TileMesh> _tileMaps=new(ReferenceEqualityComparer.Instance);
    private const int ChunkSide=16;
    private static int Chunk(int cell)=>cell>=0?cell/ChunkSide:(cell+1)/ChunkSide-1;
    public TileMesh TileMap(TileMapRecord map)
    {
        if(_tileMaps.TryGetValue(map,out var existing))return existing;
        var cells=new Dictionary<Vector2I,TileMapLayer.Cell>();
        if(map.Cells.Length==0)return _tileMaps[map]=new(0,[],cells);
        if(map.Width<1||map.Height<1||map.Cells.Length%3!=0||map.Cells.Length/3>2_000_000)
            throw new InvalidDataException("invalid tile map dimensions or cell data");
        var definitions=map.Definitions.Select(d=>
        {
            var texture=Load(d.Texture)??throw new InvalidDataException("missing tile atlas");
            if(d.U<0||d.V<0||d.U>texture.GetWidth()-map.Width||d.V>texture.GetHeight()-map.Height)
                throw new InvalidDataException("tile outside atlas image");
            return new
            {
                Handle=Get(texture),
                U=(d.U+(d.FlipX?map.Width:0))/(float)texture.GetWidth(),
                V=(d.V+(d.FlipY?map.Height:0))/(float)texture.GetHeight(),
                DU=(d.FlipX?-map.Width:map.Width)/(float)texture.GetWidth(),
                DV=(d.FlipY?-map.Height:map.Height)/(float)texture.GetHeight(),
                Cell=new TileMapLayer.Cell(d.Source,new(d.AtlasX,d.AtlasY),d.Alternate)
            };
        }).ToArray();
        var parts=new Dictionary<(int X,int Y,nint Texture),List<(int X,int Y,int Def)>>();
        for(int i=0;i<map.Cells.Length;i+=3)
        {
            int x=map.Cells[i],y=map.Cells[i+1],def=map.Cells[i+2];
            if(x is <short.MinValue or >short.MaxValue||y is <short.MinValue or >short.MaxValue||
               (uint)def>=definitions.Length||!cells.TryAdd(new(x,y),definitions[def].Cell))
                throw new InvalidDataException("invalid or duplicate tile cell");
            var key=(Chunk(x),Chunk(y),definitions[def].Handle);
            if(!parts.TryGetValue(key,out var list))parts.Add(key,list=[]);
            list.Add((x,y,def));
        }
        int at=0;
        var chunks=new List<TileChunk>(parts.Count);
        var buffer=new float[8*cells.Count];
        foreach(var (key,tiles) in parts)
        {
            int first=at/8;
            float loX=float.PositiveInfinity,hiX=float.NegativeInfinity,loY=loX,hiY=hiX;
            foreach(var (x,y,def) in tiles)
            {
                float lx=(float)x*map.Width,ly=(float)y*map.Height;
                loX=MathF.Min(loX,lx);loY=MathF.Min(loY,ly);
                hiX=MathF.Max(hiX,lx+map.Width);hiY=MathF.Max(hiY,ly+map.Height);
                var d=definitions[def];
                buffer[at++]=lx;buffer[at++]=ly;buffer[at++]=map.Width;buffer[at++]=map.Height;
                buffer[at++]=d.U;buffer[at++]=d.V;buffer[at++]=d.DU;buffer[at++]=d.DV;
            }
            chunks.Add(new(key.Texture,first,tiles.Count,new(loX,loY),new(hiX,hiY)));
        }
        fixed(float* b=buffer)
        {
            nint gpu=Gpu.s2_tiles(host,b,cells.Count);
            if(gpu==0)throw Gpu.Fail("upload tile map");
            return _tileMaps[map]=new(gpu,chunks.ToArray(),cells);
        }
    }
}

internal sealed unsafe partial class PlayerHost
{
    private void PaintTiles(TileMesh map,Transform2D transform,nint pipeline,float* paint)
    {
        float* affine=stackalloc float[6]{transform.X.X,transform.X.Y,transform.Y.X,transform.Y.Y,transform.Origin.X,transform.Origin.Y};
        foreach(var chunk in map.Chunks)
        {
            // Transform the actual occupied bounds, not the potentially much larger map.
            var a=transform*chunk.Min;var b=transform*new Vector2(chunk.Max.X,chunk.Min.Y);
            var c=transform*new Vector2(chunk.Min.X,chunk.Max.Y);var d=transform*chunk.Max;
            if(MathF.Max(MathF.Max(a.X,b.X),MathF.Max(c.X,d.X))<=0||MathF.Min(MathF.Min(a.X,b.X),MathF.Min(c.X,d.X))>=_width||
               MathF.Max(MathF.Max(a.Y,b.Y),MathF.Max(c.Y,d.Y))<=0||MathF.Min(MathF.Min(a.Y,b.Y),MathF.Min(c.Y,d.Y))>=_height)continue;
            Gpu.s2_draw_tiles_v2(_gpu,pipeline,chunk.Texture,map.Buffer,chunk.First,chunk.Count,affine,paint);
        }
    }
}
