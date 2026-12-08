using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal readonly record struct WindowPixels(Vector2 Scale)
{
    public static WindowPixels Measure(int width,int height,int pointsX,int pointsY)=>
        new(new(width/(float)pointsX,height/(float)pointsY));
    public Vector2 ToPixels(Vector2 point)=>new(point.X*Scale.X,point.Y*Scale.Y);
    public Vector2 ToPoints(Vector2 pixel)=>new(pixel.X/Scale.X,pixel.Y/Scale.Y);
}

internal readonly record struct CanvasSurface(Vector2 LogicalSize,int X,int Y,int Width,int Height)
{
    public float ScaleX=>Width/LogicalSize.X;
    public float ScaleY=>Height/LogicalSize.Y;
    public float TextScale=>MathF.Max(ScaleX,ScaleY);
    public Transform2D Transform=>new(new(ScaleX,0),new(0,ScaleY),new(X,Y));
    public Vector2 ToLogical(Vector2 screen)=>new((screen.X-X)/ScaleX,(screen.Y-Y)/ScaleY);
    public static CanvasSurface Fit(CanvasRecord? mode,int wantedX,int wantedY,int pixelsX,int pixelsY)
    {
        if(mode is null)return new(new(pixelsX,pixelsY),0,0,pixelsX,pixelsY);
        int w=pixelsX,h=pixelsY;
        if(mode.Expand)
        {
            int logicalX=wantedX,logicalY=wantedY;
            long wide=(long)w*wantedY,tall=(long)h*wantedX;
            if(wide>tall)logicalX=(int)(wide/h);
            else if(tall>wide)logicalY=(int)(tall/w);
            return new(new(logicalX,logicalY),0,0,w,h);
        }
        if(mode.KeepAspect)
        {
            if((long)w*wantedY>(long)h*wantedX)w=Math.Max(1,h*wantedX/wantedY);
            else h=Math.Max(1,w*wantedY/wantedX);
        }
        return new(new(wantedX,wantedY),(pixelsX-w+1)/2,(pixelsY-h+1)/2,w,h);
    }
}
