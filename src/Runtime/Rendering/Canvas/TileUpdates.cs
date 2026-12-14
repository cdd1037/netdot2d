using Godot;

namespace NetDot2D.Runtime;

internal sealed record TileMesh(nint Buffer,TileChunk[] Chunks,Dictionary<Vector2I,double>? AnimationDue=null)
{
    public static readonly TileMesh Empty=new(0,[]);
    // Shared by all instances of the authored map, never built for edits.
    public TileChunkIndex? Index;
}
internal sealed class TileChunkIndex(TileChunk[] chunks)
{
    public readonly Dictionary<Vector2I,int> First=new();
    public readonly int[] Next=new int[chunks.Length];

    public static TileChunkIndex Create(TileChunk[] chunks)
    {
        var index=new TileChunkIndex(chunks);
        // Reverse insertion gives each key a forward chain in buffer order.
        for(int i=chunks.Length-1;i>=0;i--)
        {
            var key=chunks[i].Key;
            index.Next[i]=index.First.GetValueOrDefault(key,-1);
            index.First[key]=i;
        }
        return index;
    }
}
internal readonly record struct TileOverride(TileMesh Mesh,long Order);
internal readonly record struct TileChunk(Vector2I Key,string Texture,bool Transpose,int First,int Count,Vector2 Min,Vector2 Max);
// Query in the same tile-local space for animation, edits and drawing. The
// inverse clip AABB is conservative under skew/rotation; drawing still checks
// each batch's actual occupied bounds.
internal readonly record struct TileWindow(int Left,int Top,int Right,int Bottom,bool Unbounded=false)
{
    private static readonly int MinChunk=TileMapLayer.ChunkAt(new(short.MinValue,0)).X;
    private static readonly int MaxChunk=TileMapLayer.ChunkAt(new(short.MaxValue,0)).X;
    public bool IsEmpty=>Right<Left||Bottom<Top;
    public long Area=>IsEmpty?0:(long)(Right-Left+1)*(Bottom-Top+1);
    public bool ShouldLookup(long count)=>!Unbounded&&Area<count;
    public bool Contains(Vector2I key)=>Unbounded||
        (key.X>=Left&&key.X<=Right&&key.Y>=Top&&key.Y<=Bottom);

    public static TileWindow FromClip(Vector2I tileSize,Transform2D transform,UiRect clip)
    {
        if(clip.Width<=0||clip.Height<=0)return new(1,1,0,0);
        float determinant=transform.Determinant();
        if(tileSize.X>0&&tileSize.Y>0&&float.IsFinite(determinant)&&determinant!=0)
        {
            // Allow a pixel of slack for inverse transform and scissor rounding.
            var local=transform.AffineInverse()*new Rect2(clip.X-1,clip.Y-1,clip.Width+2,clip.Height+2);
            double w=(double)tileSize.X*TileMapLayer.ChunkSide,h=(double)tileSize.Y*TileMapLayer.ChunkSide;
            if(float.IsFinite(local.Position.X)&&float.IsFinite(local.Position.Y)&&
               float.IsFinite(local.End.X)&&float.IsFinite(local.End.Y))
                return new((int)Math.Clamp(Math.Ceiling(local.Position.X/w)-1,MinChunk,MaxChunk+1),
                    (int)Math.Clamp(Math.Ceiling(local.Position.Y/h)-1,MinChunk,MaxChunk+1),
                    (int)Math.Clamp(Math.Floor(local.End.X/w),MinChunk-1,MaxChunk),
                    (int)Math.Clamp(Math.Floor(local.End.Y/h),MinChunk-1,MaxChunk));
        }
        // With no usable inverse, fall back to the occupied-key scan.
        return new(MinChunk,MinChunk,MaxChunk,MaxChunk,true);
    }

    internal static bool Overlaps(Vector2 min,Vector2 max,Transform2D transform,UiRect bounds)
    {
        // The four corners preserve conservative culling with rotations/shifts.
        var a=transform*min;var b=transform*new Vector2(max.X,min.Y);
        var c=transform*new Vector2(min.X,max.Y);var d=transform*max;
        return !(MathF.Max(MathF.Max(a.X,b.X),MathF.Max(c.X,d.X))<=bounds.X||
            MathF.Min(MathF.Min(a.X,b.X),MathF.Min(c.X,d.X))>=bounds.Right||
            MathF.Max(MathF.Max(a.Y,b.Y),MathF.Max(c.Y,d.Y))<=bounds.Y||
            MathF.Min(MathF.Min(a.Y,b.Y),MathF.Min(c.Y,d.Y))>=bounds.Bottom);
    }

    public Enumerator GetEnumerator()=>new(this);
    internal struct Enumerator(TileWindow window)
    {
        private int _x=window.Left-1,_y=window.Top;
        public readonly Vector2I Current=>new(_x,_y);
        public bool MoveNext()
        {
            if(window.IsEmpty)return false;
            if(++_x>window.Right){_x=window.Left;_y++;}
            return _y<=window.Bottom;
        }
    }
}

internal static class TileUpdates
{
    internal static void Collect(List<Vector2I> ready,HashSet<Vector2I> dirty,
        Dictionary<Vector2I,double>? originalDue,Dictionary<Vector2I,double>? overrideDue,
        Dictionary<Vector2I,TileOverride> overrides,double time,TileWindow visible)
    {
        ready.Clear();
        long count=(long)dirty.Count+(originalDue?.Count??0)+(overrideDue?.Count??0);
        if(count==0||visible.IsEmpty)return;
        if(visible.ShouldLookup(count))
        {
            foreach(var key in visible)
                if(dirty.Contains(key)||IsDue(overrides.ContainsKey(key)?overrideDue:originalDue,key,time))
                    ready.Add(key);
            return;
        }
        foreach(var key in dirty)
            if(visible.Contains(key))ready.Add(key);
        if(originalDue is not null)
            foreach(var (key,deadline) in originalDue)
                if(time>=deadline&&visible.Contains(key)&&!dirty.Contains(key)&&!overrides.ContainsKey(key))ready.Add(key);
        if(overrideDue is not null)
            foreach(var (key,deadline) in overrideDue)
                if(time>=deadline&&visible.Contains(key)&&!dirty.Contains(key))ready.Add(key);
    }

    private static bool IsDue(Dictionary<Vector2I,double>? deadlines,Vector2I key,double time)=>
        deadlines is not null&&deadlines.TryGetValue(key,out double next)&&time>=next;
}

internal static class TileDraws
{
    // Small camera: seek chunks by key and visit the selected parts in their
    // existing buffer order. Wide/sparse camera: stream the original buffer.
    public static bool IndexOriginal(List<int> indices,TileMesh original,
        Dictionary<Vector2I,TileOverride> overrides,TileWindow visible)
    {
        indices.Clear();
        if(original.Index is not {} index||!visible.ShouldLookup(index.First.Count))return false;
        foreach(var key in visible)
            if(!overrides.ContainsKey(key)&&index.First.TryGetValue(key,out int i))
                for(;i>=0;i=index.Next[i])indices.Add(i);
        indices.Sort();
        return true;
    }

    public static void CollectOverrides(List<TileOverride> draws,
        Dictionary<Vector2I,TileOverride> overrides,TileWindow visible)
    {
        draws.Clear();
        if(visible.IsEmpty||overrides.Count==0)return;
        if(visible.ShouldLookup(overrides.Count))
        {
            foreach(var key in visible)
                if(overrides.TryGetValue(key,out var edit)&&edit.Mesh.Buffer!=0)draws.Add(edit);
        }
        else
            foreach(var (key,edit) in overrides)
                if(edit.Mesh.Buffer!=0&&visible.Contains(key))draws.Add(edit);
        // Draw edited chunks after the original batches, in the same order
        // regardless of which lookup path the camera happens to take.
        draws.Sort(Order);
    }
    private static readonly IComparer<TileOverride> Order=Comparer<TileOverride>.Create((a,b)=>a.Order.CompareTo(b.Order));
}
