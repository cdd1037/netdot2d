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
    public Transform2D WindowTransform(WindowPixels pixels)
    {
        var local=Transform;
        return new(pixels.ToPoints(local.X),pixels.ToPoints(local.Y),pixels.ToPoints(local.Origin));
    }

    public static CanvasSurface ForWindow(Window window,int width,int height,int unscaledWidth,int unscaledHeight)
    {
        var wanted=window.ContentScaleSize;
        var canvas=window.ContentScaleMode==Window.ContentScaleModeEnum.Disabled||wanted.X<=0||wanted.Y<=0
            ?new CanvasSurface(new(unscaledWidth,unscaledHeight),0,0,width,height)
            :Fit((CanvasAspect)window.ContentScaleAspect,wanted.X,wanted.Y,width,height,window.ContentScaleStretch==Window.ContentScaleStretchEnum.Integer);
        var factor=window.ContentScaleStretch==Window.ContentScaleStretchEnum.Integer?MathF.Max(1,MathF.Floor(window.ContentScaleFactor)):window.ContentScaleFactor;
        return canvas with {LogicalSize=canvas.LogicalSize/factor};
    }

    public static CanvasSurface FromProject(CanvasRecord? project,int wantedX,int wantedY,int pixelsX,int pixelsY)
    {
        var fit=Fit(project is {Disabled:false}?project.Aspect:null,wantedX,wantedY,pixelsX,pixelsY,project?.Integer??false);
        float factor=project?.Factor??1;
        if(project?.Integer==true)factor=MathF.Max(1,MathF.Floor(factor));
        return fit with {LogicalSize=fit.LogicalSize/factor};
    }

    public static CanvasSurface Fit(CanvasAspect? aspect,int wantedX,int wantedY,int pixelsX,int pixelsY,bool integer=false)
    {
        if(aspect is null)return new(new(pixelsX,pixelsY),0,0,pixelsX,pixelsY);
        int width=pixelsX,height=pixelsY;
        if(aspect!=CanvasAspect.Ignore)
        {
            long wide=(long)width*wantedY,tall=(long)height*wantedX;
            if(wide>tall)
            {
                if(aspect is CanvasAspect.KeepHeight or CanvasAspect.Expand)wantedX=(int)(wide/height);
                else width=Math.Max(1,(int)(tall/wantedY));
            }
            else if(tall>wide)
            {
                if(aspect is CanvasAspect.KeepWidth or CanvasAspect.Expand)wantedY=(int)(tall/width);
                else height=Math.Max(1,(int)(wide/wantedX));
            }
        }
        if(integer)
        {
            int scale=Math.Max(1,Math.Min(width/wantedX,height/wantedY));
            width=wantedX*scale;height=wantedY*scale;
        }
        return new(new(wantedX,wantedY),Math.Max(0,(pixelsX-width+1)/2),Math.Max(0,(pixelsY-height+1)/2),width,height);
    }
}
