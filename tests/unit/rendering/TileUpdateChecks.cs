using Godot;
using NetDot2D.Runtime;

internal static partial class UnitChecks
{
    private static void TileUpdateVisibility()
    {
        var deadlines=new Dictionary<Vector2I,double>();
        for(int y=-128;y<128;y++)
            for(int x=-128;x<128;x++)deadlines[new(x,y)]=1;
        var ready=new List<Vector2I>();
        Vector2I first=new(7,9),second=new(-2,-3);
        var dirty=new HashSet<Vector2I>{first,second};
        var overrides=new Dictionary<Vector2I,TileOverride>();
        var overrideDue=new Dictionary<Vector2I,double>();
        TileWindow Window(Transform2D transform,UiRect clip)=>TileWindow.FromClip(new(4,4),transform,clip);
        void Collect(double time,TileWindow window)=>TileUpdates.Collect(ready,dirty,deadlines,overrideDue,overrides,time,window);
        var small=Window(Transform2D.Identity,new(453,581,10,10));
        Check(small.Area==1&&small.ShouldLookup(deadlines.Count),"small camera queries one key, not the whole animation index");
        Collect(2,small);
        Check(ready.SequenceEqual([first])&&dirty.Count==2&&deadlines.Count==65536,
            "only one of 65536 overdue chunks is scheduled; visible dirty+due is deduplicated");
        dirty.Remove(first);
        deadlines[first]=3;
        var turn=new Transform2D(MathF.PI/2,new(0,0));
        var center=turn*new Vector2(-96,-160);
        turn=turn with {Origin=new Vector2(10,10)-center};
        Collect(2,Window(turn,new(4,4,12,12)));
        Check(ready.SequenceEqual([second]),"deferred negative chunk becomes ready with rotated transform");
        dirty.Clear();
        deadlines[second]=3;
        Collect(2,Window(turn,new(4,4,12,12)));
        Check(ready.Count==0,"stationary visible chunk is not rebuilt before its next animation deadline");
        Collect(4,Window(turn,new(4,4,12,12)));
        Check(ready.SequenceEqual([second]),"returning animated chunk stays eligible after an offscreen gap");

        overrides[second]=new(TileMesh.Empty,1);
        Collect(4,Window(turn,new(4,4,12,12)));
        Check(ready.Count==0,"empty/static override suppresses the shared authored deadline");
        overrides[second]=new(new TileMesh(1,[]),1);
        overrideDue[second]=5;
        Collect(6,Window(turn,new(4,4,12,12)));
        Check(ready.SequenceEqual([second]),"edited animation keeps its own deadline");
        overrides.Clear();overrideDue.Clear();
        deadlines.Clear();deadlines[second]=3;
        var large=Window(Transform2D.Identity,new(-1e8f,-1e8f,2e8f,2e8f));
        Check(!large.ShouldLookup(deadlines.Count),"extreme zoom-out scans the sparse data, not millions of empty coordinates");
        Collect(4,large);
        Check(ready.SequenceEqual([second]),"wide sparse lookup selects the same animated chunk");
        Collect(4,Window(Transform2D.Identity,new(0,0,0,20)));
        Check(ready.Count==0,"empty scissor never schedules work");
        Collect(4,Window(Transform2D.Identity,new(1e8f,1e8f,12,12)));
        Check(ready.Count==0,"clip beyond the signed tile grid is empty");
        var reflection=new Transform2D(new(-2,0),new(.25f,1),new(-176,170));
        var onScreen=reflection*new Vector2(-96,-160);
        Collect(4,Window(reflection,new(onScreen.X-3,onScreen.Y-3,6,6)));
        Check(ready.SequenceEqual([second]),"reflected and skewed map conservatively queries the negative chunk");
        TileDrawWindow();

        var tile=new TileMapLayer.Cell(2,default,0);
        var cells=new Dictionary<Vector2I,TileMapLayer.Cell>();
        for(int y=0;y<128;y++)
            for(int x=0;x<128;x++)cells[new(x,y)]=tile;
        var definitions=new HashSet<TileMapLayer.Cell>{tile};
        var layer=new TileMapLayer();
        layer.Bind(new(4,4),cells,definitions);
        var other=new TileMapLayer();other.Bind(new(4,4),cells,definitions);
        var point=new Vector2I(4,3);
        var newPoint=new Vector2I(-17,0);
        var warmEdit=new TileMapLayer();warmEdit.Bind(new(4,4),cells,definitions);
        warmEdit.SetCell(point,2,Vector2I.Zero,4096);
        long editStart=GC.GetAllocatedBytesForCurrentThread();
        layer.SetCell(point,2,Vector2I.Zero,4096);
        long editBytes=GC.GetAllocatedBytesForCurrentThread()-editStart;
        Console.WriteLine($"Tile first-edit allocation: {editBytes} B");
        Check(editBytes<32*1024,
            "changing one authored cell does not clone the shared map");
        layer.EraseCell(point);
        layer.SetCell(newPoint,2,Vector2I.Zero);
        Check(layer.GetUsedCells().Count==16384&&layer.GetCellSourceId(point)==-1&&
            layer.GetUsedCells().Contains(newPoint)&&!layer.GetUsedCells().Contains(point)&&
            other.GetCellAlternativeTile(point)==0&&other.GetCellSourceId(newPoint)==-1,
            "instance-local additions, transforms and erasures never affect the shared map");
        layer.SetCell(point,2,Vector2I.Zero);
        layer.EraseCell(newPoint);
        Check(layer.GetUsedCells().ToHashSet().SetEquals(cells.Keys),
            "restoring an authored tile and deleting an addition restores the original grid");
        layer.DirtyChunks.Clear();
        // Warm the code paths so the allocation check measures the edit, not initialization.
        var warmup=new TileMapLayer();warmup.Bind(new(4,4),cells,definitions);warmup.Clear();
        long before=GC.GetAllocatedBytesForCurrentThread();
        layer.Clear();
        long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(allocated<32*1024&&layer.GetUsedCells().Count==0&&cells.Count==16384&&layer.DirtyChunks.Count==64,
            "clearing discards a copy-on-write grid without cloning all of its authored cells");
        layer.SetCell(new(4,3),2,Vector2I.Zero);
        Check(layer.GetUsedCells().Count==1&&layer.GetCellSourceId(new(4,3))==2,
            "editing after Clear uses the empty override and doesn't resurrect authored cells");
        Console.WriteLine($"PASS tile update selection (65536 overdue / 1 ready) and sparse edits ({editBytes} B first edit, {allocated} B Clear)");
    }
    private static void TileDrawWindow()
    {
        TileChunk Part(int x,int first)=>new(new(x,-2),"test",first%2==0,first,1,default,default);
        var parts=new[]{Part(1,0),Part(-1,1),Part(1,2),Part(5,3),Part(0,4),Part(6,5),Part(7,6)};
        var original=new TileMesh(1,parts) {Index=TileChunkIndex.Create(parts)};
        var edits=new Dictionary<Vector2I,TileOverride>
        {
            [new(0,-2)]=new(new TileMesh(2,[Part(0,0)]),2),
            [new(-1,-2)]=new(TileMesh.Empty,1),
            [new(2,-2)]=new(new TileMesh(3,[Part(2,0)]),3),
            [new(3,-2)]=new(new TileMesh(4,[Part(3,0)]),1),
            [new(8,-2)]=new(new TileMesh(5,[Part(8,0)]),4),
            [new(9,-2)]=new(TileMesh.Empty,5)
        };
        var candidates=new List<int>();
        var small=new TileWindow(-1,-2,3,-2);
        var large=new TileWindow(-6,-4,10,5);
        Check(TileDraws.IndexOriginal(candidates,original,edits,small)&&candidates.SequenceEqual([0,2]),
            "indexed drawing preserves split atlas batches and masks emptied authored chunks");
        Check(!TileDraws.IndexOriginal(candidates,original,edits,large)&&candidates.Count==0,
            "wide sparse views stream original batches without staging the whole map");

        var active=new List<TileOverride>();
        TileDraws.CollectOverrides(active,edits,small);
        Check(active.Select(d=>d.Mesh.Buffer).SequenceEqual([(nint)4,(nint)2,(nint)3]),"draw only nonempty edits in stable order");
        TileDraws.CollectOverrides(active,edits,large);
        Check(active.Select(d=>d.Mesh.Buffer).SequenceEqual([(nint)4,(nint)2,(nint)3,(nint)5]),"wide sparse scan keeps the same edited draw order");

        var grid=new TileChunk[65536];
        for(int i=0;i<grid.Length;i++)
            grid[i]=new(new(i%256-128,i/256-128),"test",false,i,1,default,default);
        var largeMap=new TileMesh(1,grid) {Index=TileChunkIndex.Create(grid)};
        var camera=TileWindow.FromClip(new(4,4),Transform2D.Identity,new(453,581,10,10));
        Check(camera.Area==1&&TileDraws.IndexOriginal(candidates,largeMap,edits,camera)&&
            candidates.Count==1&&grid[candidates[0]].Key==new Vector2I(7,9),
            "visible authored draw visits one indexed chunk in a 65536-chunk map");
    }
}
