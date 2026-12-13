using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private void PaintIntegerLetterbox()
    {
        if(_gpu!=_rootGpu||!_coloredClear||_tree?.Root.ContentScaleStretch!=Window.ContentScaleStretchEnum.Integer)return;
        int x=_surface.X,y=_surface.Y,right=x+_surface.Width,bottom=y+_surface.Height;
        if(x==0&&y==0&&right>=_width&&bottom>=_height)return;
        Gpu.s2_scissor(_gpu,0,0,_width,_height);
        var pipeline=_assets.Pipeline("default",format:_canvasFormat);
        var rect=stackalloc float[4];
        var paint=stackalloc float[8]{0,0,0,1,0,0,0,0};
        var affine=stackalloc float[6]{1,0,0,1,0,0};
        PaintBar(pipeline,rect,paint,affine,0,0,_width,y);
        PaintBar(pipeline,rect,paint,affine,0,bottom,_width,_height-bottom);
        PaintBar(pipeline,rect,paint,affine,0,y,x,_height-y);
        PaintBar(pipeline,rect,paint,affine,right,y,_width-right,_height-y);
    }

    private void PaintBar(nint pipeline,float* rect,float* paint,float* affine,int x,int y,int width,int height)
    {
        if(width<=0||height<=0)return;
        rect[0]=x;rect[1]=y;rect[2]=width;rect[3]=height;
        Gpu.s2_draw_affine(_gpu,pipeline,_white,rect,paint,affine);
    }
}
