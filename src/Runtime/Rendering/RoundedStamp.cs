using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private const int RoundedStampBudget=4*1024*1024;
    private int _roundedStampBytes;
    private readonly Dictionary<StampKey,Stamp> _roundedStamps=[];
    private readonly record struct StampKey(StyleBoxFlat.RoundedMesh Mesh,float Scale,Color Fill,Color Border);
    private readonly record struct Stamp(nint Host,nint Texture,int Left,int Top,int Width,int Height);

    // Dense axis-aligned repeats, such as battle cell overlays, need not rasterize
    // the same rounded rings dozens of times per frame. The stamp is drawn by the
    // same mesh shader at the same density, on transparent premultiplied storage.
    private bool TryDrawRoundedStamp(CanvasItem item,StyleBoxFlat.RoundedMesh mesh,(nint Handle,int VertexCount) buffer,
        int count,float* basis,float* origins,Color fill,Color border)
    {
        if(count<8||!_assets.HasQuadBatch||_disableQuadBatch||(Blend(item.ResolveMaterial())??0)!=0||
            basis[1]!=0||basis[2]!=0||basis[0]!=basis[3]||basis[0]<=0)return false;
        for(int i=0;i<count*2;i++)if(origins[i]!=MathF.Floor(origins[i]))return false;
        var key=new StampKey(mesh,basis[0],fill,border);
        if(!_roundedStamps.TryGetValue(key,out var stamp))
        {
            float x0=float.PositiveInfinity,y0=x0,x1=float.NegativeInfinity,y1=x1;
            foreach(var vertex in mesh.Vertices)
            {
                var p=vertex.Point*key.Scale;
                x0=Math.Min(x0,p.X);y0=Math.Min(y0,p.Y);x1=Math.Max(x1,p.X);y1=Math.Max(y1,p.Y);
            }
            if(!float.IsFinite(x0)||!float.IsFinite(y0)||!float.IsFinite(x1)||!float.IsFinite(y1)||
                x0< -512||y0< -512||x1>512||y1>512)return false;
            int left=(int)MathF.Floor(x0),top=(int)MathF.Floor(y0),width=(int)MathF.Ceiling(x1)-left,height=(int)MathF.Ceiling(y1)-top;
            if(width<=0||height<=0||_roundedStamps.Count>=64||4*width*height>RoundedStampBudget-_roundedStampBytes)return false;
            nint host=Gpu.s2_open_offscreen(_rootGpu,width,height);
            if(host==0)return false;
            bool ready=false;
            try
            {
                Gpu.s2_target_transparent(host,1);
                var pipe=_assets.Program("rounded").Handle;
                if(Gpu.s2_begin_v2(host,0)==0)return false;
                float* ink=stackalloc float[8];
                SetTint(ink,fill);SetTint(ink+4,border);
                float* local=stackalloc float[2]{-left,-top};
                Gpu.s2_draw_rounded(host,pipe,buffer.Handle,buffer.VertexCount,mesh.Vertices.Length,1,basis,local,ink);
                ready=Gpu.s2_end(host,null)!=0;
                if(!ready)return false;
                stamp=new(host,Gpu.s2_target(host),left,top,width,height);
                _roundedStamps.Add(key,stamp);
                _roundedStampBytes+=4*width*height;
            }
            finally
            {
                if(!ready){Gpu.s2_abort_frame(host);Gpu.s2_close(host);}
            }
        }
        nint premult=_assets.Program("default",5,_canvasFormat).Handle;
        float* rect=stackalloc float[4]{0,0,stamp.Width,stamp.Height};
        float* affine=stackalloc float[6];
        float* paint=stackalloc float[PaintLength];
        new Span<float>(paint,PaintLength).Clear();
        WriteAffine(Transform2D.Identity,affine);
        SetTint(paint,Colors.White);
        for(int i=0;i<count;i++)
        {
            rect[0]=origins[2*i]+stamp.Left;rect[1]=origins[2*i+1]+stamp.Top;
            DrawShaderQuad(premult,item,stamp.Texture,rect,paint,affine,null,null,false,
                textureWidth:stamp.Width,textureHeight:stamp.Height);
        }
        return true;
    }

    private void DisposeRoundedStamps()
    {
        foreach(var stamp in _roundedStamps.Values)Gpu.s2_close(stamp.Host);
        _roundedStamps.Clear();_roundedStampBytes=0;
    }
}
