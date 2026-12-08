using Godot;
namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private readonly Dictionary<CanvasItem,(long Revision,nint Buffer)> _solidBatches=[];
    private nint GetSolidBatch(CanvasItem item,IReadOnlyList<CanvasItem.Rectangle> commands)
    {
        if(_solidBatches.TryGetValue(item,out var found))
        {
            if(found.Revision==item.DrawRevision)return found.Buffer;
            ReleaseSolidBatch(item);
        }
        int count=commands.Sum(cmd=>cmd.Geometry?.Length??0);
        if(count==0)return 0;
        if(count>1_000_000)throw new InvalidDataException("one canvas mesh exceeds the vertex budget");
        float[] data=new float[checked(8*count)];
        int i=0;
        foreach(var cmd in commands)
            if(cmd.Geometry is {} vertices)
                foreach(var v in vertices)
                {
                    data[i]=v.Point.X;data[i+1]=v.Point.Y;data[i+2]=v.Coverage;i+=8;
                }
        nint buffer;
        fixed(float* p=data)buffer=Gpu.s2_tiles(_gpu,p,count);
        if(buffer==0)throw Gpu.Fail("solid mesh");
        _solidBatches.Add(item,(item.DrawRevision,buffer));
        return buffer;
    }
    private void ReleaseSolidBatch(Node node)
    {
        if(node is CanvasItem item&&_solidBatches.Remove(item,out var mesh))Gpu.s2_free_tiles(_gpu,mesh.Buffer);
    }
    private void ClearSolidBatches()
    {
        foreach(var mesh in _solidBatches.Values)Gpu.s2_free_tiles(_gpu,mesh.Buffer);
        _solidBatches.Clear();
    }
}
