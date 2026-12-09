using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    // Four SDL uniform banks, each at most 4096 bytes.
    private const int CanvasQuadWords=24,CanvasQuadCapacity=4*42;
    private readonly bool _disableQuadBatch=Environment.GetEnvironmentVariable("NETDOT2D_FORCE_UNBATCHED_QUADS")=="1";
    private float[]? _quadBatch;
    private int _quadCount;
    private QuadState _quadState;
    private readonly record struct QuadState(nint Program,nint Texture,bool Linear,int Repeat);

    private bool QueueCanvasQuad(nint program,nint texture,float* rect,float* paint,float* affine,
        float* uv,float* clip,bool linear,CanvasItem.TextureRepeatEnum repeat,int textureWidth,int textureHeight)
    {
        if(_disableQuadBatch||!_assets.HasQuadBatch||!_assets.TryGetQuadVariant(program,out _))return false;
        if(!linear&&texture!=_white&&!StableNearest(rect,affine,uv,textureWidth,textureHeight))return false;
        var state=new QuadState(program,texture,linear,(int)repeat);
        if(_quadCount==CanvasQuadCapacity||_quadCount>0&&_quadState!=state)FlushCanvasQuads();
        _quadState=state;
        var buffer=(_quadBatch??=new float[CanvasQuadWords*CanvasQuadCapacity]).AsSpan(_quadCount*CanvasQuadWords,CanvasQuadWords);
        new ReadOnlySpan<float>(rect,4).CopyTo(buffer);
        new ReadOnlySpan<float>(affine,6).CopyTo(buffer[4..]);
        if(uv==null){buffer[12]=0;buffer[13]=0;buffer[14]=1;buffer[15]=1;}
        else new ReadOnlySpan<float>(uv,4).CopyTo(buffer[12..]);
        if(clip==null){buffer[16]=1;buffer[17]=1;buffer[18]=-1;buffer[19]=-1;}
        else new ReadOnlySpan<float>(clip,4).CopyTo(buffer[16..]);
        new ReadOnlySpan<float>(paint,4).CopyTo(buffer[20..]);
        _quadCount++;
        return true;
    }

    private static bool StableNearest(float* rect,float* affine,float* uv,int textureWidth,int textureHeight)
    {
        // Near a texel boundary the instanced and single-quad shaders can interpolate
        // on opposite sides of a nearest sample. Keep unknown/fractional transforms
        // and aligned draws with possible exact half-step ties on the original path.
        if(affine[1]!=0||affine[2]!=0||textureWidth<=0||textureHeight<=0)return false;
        return Axis(rect[0],rect[2],affine[0],affine[4],uv==null?0:uv[0],uv==null?1:uv[2],textureWidth)&&
            Axis(rect[1],rect[3],affine[3],affine[5],uv==null?0:uv[1],uv==null?1:uv[3],textureHeight);

        static bool Axis(float origin,float size,float scale,float translate,float source,float extent,int texture)
        {
            if(texture==1)return true;
            float pixelStart=origin*scale+translate,pixels=MathF.Abs(size*scale);
            float texStart=source*texture,texels=MathF.Abs(extent*texture);
            if(!InRange(pixelStart)||!InRange(pixels)||!InRange(texStart)||!InRange(texels)||
                pixelStart!=MathF.Truncate(pixelStart)||pixels!=MathF.Truncate(pixels))return false;
            int p=(int)pixels,t=(int)MathF.Round(texels);
            if(p==0||t==0)return false;
            float uncertainty=MathF.Abs(texStart-MathF.Round(texStart))+MathF.Abs(texels-t)+
                (MathF.Abs(texStart)+texels+1)*.000001f;
            if(p==t)return uncertainty<.5f;
            int a=p,b=t;
            while(b!=0)(a,b)=(b,a%b);
            // At a pixel center the sampled coordinate is (k+1/2)*t/p
            // relative to the integer UV start. It is never integral when reduced t is odd.
            return ((t/a)&1)!=0&&uncertainty<(float)a/(2*p);
        }
        static bool InRange(float v)=>MathF.Abs(v)<=65536;
    }

    private void FlushCanvasQuads()
    {
        int count=_quadCount;
        if(count==0)return;
        _quadCount=0;
        var state=_quadState;
        fixed(float* p=_quadBatch!)
        {
            if(count==1)
            {
                var paint=stackalloc float[8]{p[20],p[21],p[22],p[23],0,0,0,0};
                if(state.Repeat is 2 or 3)
                {
                    if(Gpu.s2_draw_canvas_v2(_gpu,state.Program,state.Texture,p,paint,p+4,p+12,p+16,
                        state.Linear?1:0,0,null,0,0,state.Repeat)==0)
                        throw Gpu.Fail("draw repeating canvas quad");
                }
                else Gpu.s2_draw_region(_gpu,state.Program,state.Texture,p,paint,p+4,p+12,p+16,state.Linear?1:0);
                return;
            }
            _assets.TryGetQuadVariant(state.Program,out var variant);
            var pipeline=_assets.Program("quad_batch",variant.Blend,variant.Format).Handle;
            if(Gpu.s2_draw_quad_batch(_gpu,pipeline,state.Texture,p,count,state.Linear?1:0,state.Repeat)==0)
                throw Gpu.Fail("draw canvas quads");
        }
    }
}
