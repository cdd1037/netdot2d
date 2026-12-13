using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed record TileMesh(nint Buffer,TileChunk[] Chunks,Dictionary<Vector2I,double>? AnimationDue=null)
{
    public static readonly TileMesh Empty=new(0,[]);
}
internal readonly record struct TileChunk(Vector2I Key,string Texture,bool Transpose,int First,int Count,Vector2 Min,Vector2 Max);
internal readonly record struct TileVisual(string Texture,float U,float V,float DU,float DV,bool FlipX,bool FlipY,bool Transpose)
{
    public TileVisual Orient(int flags)
    {
        bool transpose=(flags&TileMapLayer.Transpose)!=0;
        return this with {Transpose=Transpose!=transpose,
            FlipX=((flags&TileMapLayer.FlipH)!=0)!=(transpose?FlipY:FlipX),
            FlipY=((flags&TileMapLayer.FlipV)!=0)!=(transpose?FlipX:FlipY)};
    }
}
internal readonly record struct TileFrame(TileVisual Visual,double End);
internal sealed record TileDefinition(TileVisual Still,TileFrame[]? Frames)
{
    public TileVisual At(double time,out double next)
    {
        if(Frames is not {} frames){next=double.PositiveInfinity;return Still;}
        double phase=time%frames[^1].End;
        foreach(var frame in frames)
            if(phase<frame.End)
            {
                next=Math.Max(Math.BitIncrement(time),time+(frame.End-phase));
                return frame.Visual;
            }
        throw new InvalidDataException("invalid tile animation duration");
    }
}
internal sealed record TileAtlas(Vector2I Size,Dictionary<TileMapLayer.Cell,TileDefinition> Definitions,
    HashSet<TileMapLayer.Cell> CellKinds,Dictionary<Vector2I,TileMapLayer.Cell> Cells,TileMesh Original,string[] TextureKeys)
{
    public TileVisual Resolve(TileMapLayer.Cell cell,double time,out double next)
    {
        if(Definitions.TryGetValue(cell,out var definition))return definition.At(time,out next);
        return Definitions[TileMapLayer.Untransformed(cell)].At(time,out next).Orient(cell.Alternate);
    }
}
internal sealed class TileLayerState(TileAtlas atlas,Assets assets)
{
    public readonly TileAtlas Atlas=atlas;
    // The cached mesh only names textures. The actual tile layer keeps them resident.
    public readonly Dictionary<string,Texture2D> Textures=atlas.TextureKeys.ToDictionary(key=>key,key=>assets.Load(key)!,StringComparer.Ordinal);
    public readonly Dictionary<Vector2I,TileMesh> Overrides=new();
    public readonly Dictionary<Vector2I,double>? AnimationDue=atlas.Definitions.Values.Any(d=>d.Frames is not null)
        ?new(atlas.Original.AnimationDue??[]):null;
}

internal sealed unsafe partial class Assets
{
    private readonly Dictionary<TileMapRecord,TileAtlas> _tileMaps=new(ReferenceEqualityComparer.Instance);

    public TileAtlas TileMap(TileMapRecord map)
    {
        if(_tileMaps.TryGetValue(map,out var existing))return existing;
        var cells=new Dictionary<Vector2I,TileMapLayer.Cell>();
        var size=new Vector2I(map.Width,map.Height);
        var visuals=new Dictionary<TileMapLayer.Cell,TileDefinition>();
        if(map.Cells.Length==0&&map.Definitions.Length==0)return _tileMaps[map]=new(size,visuals,[],cells,TileMesh.Empty,[]);
        if(map.Width<1||map.Height<1||map.Cells.Length%3!=0||map.Cells.Length/3>2_000_000)
            throw new InvalidDataException("invalid tile map dimensions or cell data");
        var definitions=map.Definitions.Select(d=>
        {
            var texture=Load(d.Texture)??throw new InvalidDataException("missing tile atlas");
            TileVisual Visual(int u,int v)
            {
                if(u<0||v<0||u>texture.GetWidth()-map.Width||v>texture.GetHeight()-map.Height)
                    throw new InvalidDataException("tile outside atlas image");
                if(d.Transpose&&map.Width!=map.Height)throw new InvalidDataException("transposed atlas tiles require square cells");
                return new TileVisual(d.Texture,u/(float)texture.GetWidth(),v/(float)texture.GetHeight(),
                    map.Width/(float)texture.GetWidth(),map.Height/(float)texture.GetHeight(),d.FlipX,d.FlipY,d.Transpose);
            }
            var cell=new TileMapLayer.Cell(d.Source,new(d.AtlasX,d.AtlasY),d.Alternate);
            TileFrame[]? frames=null;
            if(d.Frames is {} data)
            {
                if(data.Length<2||data[0].U!=d.U||data[0].V!=d.V)
                    throw new InvalidDataException("invalid tile animation frames");
                double previous=0;
                frames=new TileFrame[data.Length];
                for(int i=0;i<data.Length;i++)
                {
                    var frame=data[i];
                    if(!double.IsFinite(frame.End)||frame.End<=previous)throw new InvalidDataException("invalid tile animation duration");
                    frames[i]=new(Visual(frame.U,frame.V),frame.End);previous=frame.End;
                }
            }
            if(!visuals.TryAdd(cell,new(Visual(d.U,d.V),frames)))throw new InvalidDataException("duplicate tile definition");
            return cell;
        }).ToArray();
        for(int i=0;i<map.Cells.Length;i+=3)
        {
            int x=map.Cells[i],y=map.Cells[i+1],def=map.Cells[i+2];
            if(x is <short.MinValue or >short.MaxValue||y is <short.MinValue or >short.MaxValue||
               (uint)def>=definitions.Length||!cells.TryAdd(new(x,y),definitions[def]))
                throw new InvalidDataException("invalid or duplicate tile cell");
        }
        var atlas=new TileAtlas(size,visuals,new(visuals.Keys),cells,TileMesh.Empty,
            map.Definitions.Select(d=>d.Texture).Distinct(StringComparer.Ordinal).ToArray());
        return _tileMaps[map]=atlas with {Original=UploadTiles(atlas,cells)};
    }

    public TileMesh UploadTiles(TileAtlas atlas,IEnumerable<KeyValuePair<Vector2I,TileMapLayer.Cell>> cells,double time=0)
    {
        Dictionary<Vector2I,double>? animationDue=null;
        var parts=new Dictionary<(Vector2I Chunk,string Texture,bool Transpose),List<(Vector2I Pos,TileVisual Visual)>>();
        int count=0;
        foreach(var (pos,cell) in cells)
        {
            var visual=atlas.Resolve(cell,time,out double next);
            var chunk=TileMapLayer.ChunkAt(pos);
            if(double.IsFinite(next))
            {
                animationDue??=new();
                if(!animationDue.TryGetValue(chunk,out double current)||next<current)animationDue[chunk]=next;
            }
            var key=(chunk,visual.Texture,visual.Transpose);
            if(!parts.TryGetValue(key,out var list))parts.Add(key,list=[]);
            list.Add((pos,visual));count++;
        }
        if(count==0)return TileMesh.Empty;
        int at=0;
        var chunks=new List<TileChunk>(parts.Count);
        var buffer=new float[8*count];
        var size=atlas.Size;
        foreach(var (key,tiles) in parts)
        {
            int first=at/8;
            float loX=float.PositiveInfinity,hiX=float.NegativeInfinity,loY=loX,hiY=hiX;
            foreach(var (pos,v) in tiles)
            {
                float lx=(float)pos.X*size.X,ly=(float)pos.Y*size.Y;
                loX=MathF.Min(loX,lx);loY=MathF.Min(loY,ly);
                hiX=MathF.Max(hiX,lx+size.X);hiY=MathF.Max(hiY,ly+size.Y);
                // A transposed group stores Y/X positions and uses a swapped
                // affine basis at draw time. This retains the same instance ABI.
                buffer[at++]=key.Transpose?ly:lx;buffer[at++]=key.Transpose?lx:ly;
                buffer[at++]=size.X;buffer[at++]=size.Y;
                bool flipU=key.Transpose?v.FlipY:v.FlipX,flipV=key.Transpose?v.FlipX:v.FlipY;
                buffer[at++]=flipU?v.U+v.DU:v.U;buffer[at++]=flipV?v.V+v.DV:v.V;
                buffer[at++]=flipU?-v.DU:v.DU;buffer[at++]=flipV?-v.DV:v.DV;
            }
            chunks.Add(new(key.Chunk,key.Texture,key.Transpose,first,tiles.Count,new(loX,loY),new(hiX,hiY)));
        }
        fixed(float* b=buffer)
        {
            nint gpu=Gpu.s2_tiles(host,b,count);
            if(gpu==0)throw Gpu.Fail("upload tile map");
            return new(gpu,chunks.ToArray(),animationDue);
        }
    }
}

internal sealed unsafe partial class PlayerHost
{
    private void UpdateTiles(TileMapLayer map,TileLayerState layer)
    {
        if(layer.AnimationDue is {} deadlines)
            foreach(var (chunk,end) in deadlines)
                if(_tileTime>=end)map.DirtyChunks.Add(chunk);
        foreach(var key in map.DirtyChunks)
        {
            var updated=_assets.UploadTiles(layer.Atlas,CellsInChunk(map,key),_tileTime);
            if(layer.AnimationDue is {} next)
            {
                if(updated.AnimationDue is {} due)next[key]=due[key];
                else next.Remove(key);
            }
            if(layer.Overrides.TryGetValue(key,out var old)&&old.Buffer!=0)Gpu.s2_free_tiles(_gpu,old.Buffer);
            layer.Overrides[key]=updated;
        }
        map.DirtyChunks.Clear();
    }

    private static IEnumerable<KeyValuePair<Vector2I,TileMapLayer.Cell>> CellsInChunk(TileMapLayer map,Vector2I key)
    {
        int x=key.X*TileMapLayer.ChunkSide,y=key.Y*TileMapLayer.ChunkSide;
        for(int row=0;row<TileMapLayer.ChunkSide;row++)
        for(int column=0;column<TileMapLayer.ChunkSide;column++)
        {
            var pos=new Vector2I(x+column,y+row);
            if(map.TryGetCell(pos,out var cell))yield return new(pos,cell);
        }
    }

    private void ReleaseTileOverrides(Node node)
    {
        if(node is not TileMapLayer map||!_tiles.TryGetValue(map,out var layer))return;
        foreach(var (key,mesh) in layer.Overrides)
        {
            if(mesh.Buffer!=0)Gpu.s2_free_tiles(_gpu,mesh.Buffer);
            // The same node can return to the tree. Its C# cell state survives.
            map.DirtyChunks.Add(key);
        }
        layer.Overrides.Clear();
    }

    private void PaintTiles(TileLayerState layer,Transform2D transform,nint pipeline,float* paint)
    {
        float* affine=stackalloc float[6]{transform.X.X,transform.X.Y,transform.Y.X,transform.Y.Y,transform.Origin.X,transform.Origin.Y};
        float* transposed=stackalloc float[6]{affine[2],affine[3],affine[0],affine[1],affine[4],affine[5]};
        var original=layer.Atlas.Original;
        foreach(var chunk in original.Chunks)
            if(!layer.Overrides.ContainsKey(chunk.Key))DrawTileChunk(layer,original.Buffer,chunk,transform,pipeline,chunk.Transpose?transposed:affine,paint);
        foreach(var mesh in layer.Overrides.Values)
        foreach(var chunk in mesh.Chunks)DrawTileChunk(layer,mesh.Buffer,chunk,transform,pipeline,chunk.Transpose?transposed:affine,paint);
    }

    private void DrawTileChunk(TileLayerState layer,nint buffer,TileChunk chunk,Transform2D transform,nint pipeline,float* affine,float* paint)
    {
        // Transform the occupied bounds, not the potentially much larger map.
        var a=transform*chunk.Min;var b=transform*new Vector2(chunk.Max.X,chunk.Min.Y);
        var c=transform*new Vector2(chunk.Min.X,chunk.Max.Y);var d=transform*chunk.Max;
        var bounds=_clipGroupPixels is {} group ? new UiRect(0,0,group.Width,group.Height) :
            new UiRect(_surface.X,_surface.Y,_surface.Width,_surface.Height);
        if(MathF.Max(MathF.Max(a.X,b.X),MathF.Max(c.X,d.X))<=bounds.X||
           MathF.Min(MathF.Min(a.X,b.X),MathF.Min(c.X,d.X))>=bounds.Right||
           MathF.Max(MathF.Max(a.Y,b.Y),MathF.Max(c.Y,d.Y))<=bounds.Y||
           MathF.Min(MathF.Min(a.Y,b.Y),MathF.Min(c.Y,d.Y))>=bounds.Bottom)return;
        Gpu.s2_draw_tiles_v2(_gpu,pipeline,_assets.Get(layer.Textures[chunk.Texture]),buffer,chunk.First,chunk.Count,affine,paint);
    }
}
