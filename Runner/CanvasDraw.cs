using Godot;

namespace Slim2D.Runner;

internal sealed unsafe partial class PlayerHost
{
    private void PaintDrawList(CanvasItem item,Transform2D transform,float* rect,float* paint,float* affine)
    {
        var commands=item.DrawList();
        if(commands.Count==0)return;
        var program=_assets.Program("default").Handle;
        affine[0]=transform.X.X;affine[1]=transform.X.Y;affine[2]=transform.Y.X;affine[3]=transform.Y.Y;
        affine[4]=transform.Origin.X;affine[5]=transform.Origin.Y;
        for(int i=0;i<commands.Count;i++)
        {
            var cmd=commands[i];
            paint[0]=cmd.Color.R;paint[1]=cmd.Color.G;paint[2]=cmd.Color.B;paint[3]=cmd.Color.A;
            var (p,s)=cmd.Rect;
            if(cmd.Texture is {} texture)
            {
                rect[0]=p.X;rect[1]=p.Y;rect[2]=s.X;rect[3]=s.Y;
                SubmitTexture(program,item,texture,cmd.Source,cmd.FilterClip,rect,paint,affine);
            }
            else if(cmd.Filled)Draw(p.X,p.Y,s.X,s.Y);
            else
            {
                float w=MathF.Min(cmd.Width,MathF.Min(s.X,s.Y)/2);
                Draw(p.X,p.Y,s.X,w);Draw(p.X,p.Y+s.Y-w,s.X,w);
                Draw(p.X,p.Y+w,w,s.Y-2*w);Draw(p.X+s.X-w,p.Y+w,w,s.Y-2*w);
            }
        }
        void Draw(float x,float y,float w,float h,nint texture=0)
        {
            if(w<=0||h<=0)return;
            rect[0]=x;rect[1]=y;rect[2]=w;rect[3]=h;
            Gpu.s2_draw_affine(_gpu,program,texture==0?_white:texture,rect,paint,affine);
        }
    }
    private void SubmitTexture(nint program,CanvasItem item,Texture2D texture,Rect2? source,bool filterClip,float* rect,float* paint,float* affine)
    {
        bool linear=item.UsesLinearTextureFilter();
        if(texture is not AtlasTexture&&source is null&&!linear)
        {
            Gpu.s2_draw_affine(_gpu,program,_assets.Get(texture),rect,paint,affine);return;
        }
        if(texture is AtlasTexture)
        {
            float x=rect[0],y=rect[1],signX=rect[2]<0?-1:1,signY=rect[3]<0?-1:1;
            var output=new Rect2(x,y,MathF.Abs(rect[2]),MathF.Abs(rect[3]));
            if(!TextureRegions.Resolve(texture,output,source,filterClip,out var sheet,out var mapped,out source,out filterClip))return;
            rect[0]=x+(mapped.Position.X-x)*signX;rect[1]=y+(mapped.Position.Y-y)*signY;
            rect[2]=mapped.Size.X*signX;rect[3]=mapped.Size.Y*signY;
            texture=sheet;
        }
        var w=texture.GetWidth();var h=texture.GetHeight();
        var region=source??new Rect2(0,0,w,h);
        var uv=stackalloc float[]{region.Position.X/w,region.Position.Y/h,region.Size.X/w,region.Size.Y/h};
        var clip=stackalloc float[]{1,1,-1,-1};
        if(filterClip)
        {
            float x=MathF.Min(.5f,region.Size.X/2),y=MathF.Min(.5f,region.Size.Y/2);
            clip[0]=(region.Position.X+x)/w;clip[1]=(region.Position.Y+y)/h;
            clip[2]=(region.End.X-x)/w;clip[3]=(region.End.Y-y)/h;
        }
        Gpu.s2_draw_region(_gpu,program,_assets.Get(texture),rect,paint,affine,uv,clip,linear?1:0);
    }

}
