using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class Assets
{
    private readonly Dictionary<string,WeakReference<Curve2D>> _curves=new(StringComparer.Ordinal);
    public Curve2D BuildCurve2D(Curve2DRecord record)
    {
        WeakReference<Curve2D>? cached=null;
        if(record.Id is not null&&_curves.TryGetValue(record.Id,out cached)&&
            cached.TryGetTarget(out var existing)&&!existing.Disposed)return existing;
        var curve=new Curve2D{BakeInterval=record.BakeInterval};
        foreach(var point in record.Points)
            curve.AddPoint(new(point.X,point.Y),new(point.InX,point.InY),new(point.OutX,point.OutY));
        if(record.Id is not null)
        {
            if(cached is null)_curves.Add(record.Id,new(curve));
            else cached.SetTarget(curve);
        }
        return curve;
    }
}
