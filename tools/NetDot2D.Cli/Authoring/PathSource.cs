using NetDot2D.Pack;

namespace NetDot2D.Cli.Authoring;

internal sealed partial class SourceExporter
{
    private readonly Dictionary<string,Curve2DRecord> _curves=new(StringComparer.Ordinal);

    private PathRecord? ReadPathCurve(AuthoredValue? reference)
    {
        if(reference is not {Value.Data:not null})return null;
        var (resource,_)=Resource(reference,"Curve2D");
        if(resource.Properties.GetValueOrDefault("resource_local_to_scene")?.Bool()==true)
            throw reference.Value.Error("scene-local Curve2D is not supported");
        if(_curves.TryGetValue(resource.At,out var existing))return new(existing);
        var properties=resource.Properties;
        var points=properties.GetValueOrDefault("_data") is {} raw
            ?AnimationMap(raw).GetValueOrDefault("points"):null;
        Value[] values=points is null?[]:points.Data is Call {Name:"PackedVector2Array"} packed
            ?packed.Args:throw points.Error("expected Curve2D PackedVector2Array");
        if(values.Length%6!=0||values.Length/6>10000||
            (properties.GetValueOrDefault("point_count")?.Int()??values.Length/6)!=values.Length/6)
            throw reference.Value.Error("inconsistent or oversized Curve2D point data");
        var result=new CurvePointRecord[values.Length/6];
        for(int n=0;n<result.Length;n++)
        {
            int i=n*6;
            result[n]=new(values[i+4].Float(),values[i+5].Float(),values[i].Float(),
                values[i+1].Float(),values[i+2].Float(),values[i+3].Float());
        }
        float interval=properties.GetValueOrDefault("bake_interval")?.Float()??5;
        if(interval<=0)throw reference.Value.Error("Curve2D bake interval must be positive");
        var curve=new Curve2DRecord(resource.At,interval,result);
        _curves.Add(resource.At,curve);
        return new(curve);
    }
}
