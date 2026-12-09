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
    private readonly Dictionary<StyleBoxFlat.RoundedMesh,(nint Handle,int VertexCount)> _roundBuffers=new(ReferenceEqualityComparer.Instance);
    private bool CanDrawRounded(CanvasItem item,StyleBoxFlat style)=>
        _assets.HasRoundedMesh&&style.HasRoundedMesh&&item.ResolveMaterial() is not ShaderMaterial;
    private void DrawRounded(CanvasItem item,StyleBoxFlat style,Vector2 size,Transform2D transform,float* origins,int count,float* affine)
    {
        float density=MathF.Max(transform.X.Length(),transform.Y.Length());
        if(!float.IsFinite(density)||density<=0)return;
        var mesh=style.GetRoundedMesh(size,density);
        if(mesh.Vertices.Length==0)return;
        var buffer=GetRoundedBuffer(mesh);
        var mod=item.ResolveModulation();
        var fill=style.BgColor*mod;var border=style.BorderColor*mod;
        if(TryDrawRoundedStamp(item,mesh,buffer,count,affine,origins,fill,border))return;
        FlushCanvasQuads();
        float* colors=stackalloc float[8];
        SetTint(colors,fill);SetTint(colors+4,border);
        var pipe=_assets.Program("rounded",Blend(item.ResolveMaterial()),_canvasFormat).Handle;
        Gpu.s2_draw_rounded(_gpu,pipe,buffer.Handle,buffer.VertexCount,mesh.Vertices.Length,count,affine,origins,colors);
    }
    private (nint Handle,int VertexCount) GetRoundedBuffer(StyleBoxFlat.RoundedMesh mesh)
    {
        if(!_roundBuffers.TryGetValue(mesh,out var buffer))
        {
            if(_roundBuffers.Count>=128)ClearRounded();
            var vertices=new Dictionary<StyleBoxFlat.MeshVertex,ushort>();
            var indices=new ushort[mesh.Vertices.Length];
            var data=new float[4*mesh.Vertices.Length];
            for(int i=0;i<mesh.Vertices.Length;i++)
            {
                var v=mesh.Vertices[i];
                if(!vertices.TryGetValue(v,out var index))
                {
                    index=(ushort)vertices.Count;
                    vertices.Add(v,index);
                    int at=4*index;
                    data[at]=v.Point.X;data[at+1]=v.Point.Y;data[at+2]=v.Border;data[at+3]=v.Coverage;
                }
                indices[i]=index;
            }
            nint handle;
            fixed(float* p=data)fixed(ushort* q=indices)
                handle=Gpu.s2_rounded_buffer(_gpu,p,vertices.Count,q,indices.Length);
            if(handle==0)throw Gpu.Fail("rounded style mesh");
            _roundBuffers.Add(mesh,buffer=(handle,vertices.Count));
        }
        return buffer;
    }
    private void ClearRounded()
    {
        foreach(var buffer in _roundBuffers.Values)Gpu.s2_free_tiles(_gpu,buffer.Handle);
        _roundBuffers.Clear();
    }
    private void ClearSolidBatches()
    {
        foreach(var mesh in _solidBatches.Values)Gpu.s2_free_tiles(_gpu,mesh.Buffer);
        _solidBatches.Clear();ClearRounded();DisposeRoundedStamps();
    }
}
