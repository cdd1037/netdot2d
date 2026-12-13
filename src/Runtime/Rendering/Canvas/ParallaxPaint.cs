using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private Dictionary<Node2D,Parallax2D>? _parallaxLayers;
    private readonly Dictionary<Parallax2D,ParallaxFrame> _parallaxFrames=[];
    private readonly record struct ParallaxFrame(Transform2D ViewBasis,Vector2 WorldOrigin,Vector2 VisualOrigin,
        Vector2 PeriodX,Vector2 PeriodY,int RepeatsX,int RepeatsY);

    private void RebuildParallaxLayers()
    {
        _parallaxLayers?.Clear();
        if(!Array.Exists(_nodes,static node=>node is Parallax2D))return;
        _parallaxLayers??=[];
        foreach(var node in _nodes)
        {
            if(node is not Node2D canvas||canvas is BackBufferCopy)continue;
            // A non-2D parent ends this visual background branch.
            for(Node2D? item=canvas;item is not null;item=item.Parent as Node2D)
                if(item is Parallax2D layer){_parallaxLayers.Add(canvas,layer);break;}
        }
    }

    private ParallaxFrame GetParallaxFrame(Parallax2D layer)
    {
        if(_parallaxFrames.TryGetValue(layer,out var frame))return frame;
        var view=layer.GetCanvasTransform();
        var world=layer.GetGlobalTransform();
        var period=layer.RepeatSize;
        Vector2 cameraOrigin=view.AffineInverse().Origin;
        // Compute the phase in the layer's local basis. The repeated cell nearest
        // the top-left camera edge remains bounded even after long reverse scrolling.
        var worldBasis=world with {Origin=default};
        var inverse=worldBasis.AffineInverse();
        var travel=inverse.BasisXform(cameraOrigin);
        var origin=inverse.BasisXform(world.Origin);
        var phase=new Vector2(
            Phase(origin.X+(double)layer.ScrollOffset.X-(double)travel.X*layer.ScrollScale.X,period.X),
            Phase(origin.Y+(double)layer.ScrollOffset.Y-(double)travel.Y*layer.ScrollScale.Y,period.Y));
        var viewBasis=view with {Origin=default};
        var basis=viewBasis*worldBasis;
        frame=new(viewBasis,world.Origin,basis.BasisXform(phase),
            basis.X*(period.X>0?period.X:1),basis.Y*(period.Y>0?period.Y:1),
            period.X>0?layer.RepeatTimes:0,period.Y>0?layer.RepeatTimes:0);
        _parallaxFrames.Add(layer,frame);
        return frame;
    }

    private static float Phase(double position,float period)
    {
        if(period<=0)return (float)position;
        double remainder=position%period;
        return (float)(remainder>0?remainder-period:remainder);
    }

    private void PaintParallaxItem(Node2D item,Parallax2D layer,Transform2D surface,
        float* rect,float* paint,float* affine,UiRect? clip,ref UiRect? activeClip)
    {
        var commands=item.DrawList();
        if(commands.Count==0&&item is not (Sprite2D {Texture:not null} or
            AnimatedSprite2D {CurrentTexture:not null} or TileMapLayer {Enabled:true}))return;
        var frame=GetParallaxFrame(layer);
        var world=item.GetGlobalTransform();
        // Apply the small wrapped origin directly instead of adding two large,
        // opposite camera offsets and losing fractional pixels.
        var logical=(frame.ViewBasis*world) with
        {
            Origin=frame.VisualOrigin+frame.ViewBasis.BasisXform(world.Origin-frame.WorldOrigin),
        };
        int x0=-frame.RepeatsX/2,y0=-frame.RepeatsY/2;
        int x1=x0+frame.RepeatsX,y1=y0+frame.RepeatsY;
        // Plain sprites can skip whole rows and columns without touching their
        // draw path. Shader vertices or custom _Draw can extend beyond the rect.
        if(!_forceUnculledSprites&&(frame.RepeatsX+1)*(frame.RepeatsY+1)>=8&&
            item is Sprite2D {Texture:{} texture} sprite&&texture is not ViewportTexture&&
            item.ResolveMaterial() is not ShaderMaterial&&commands.Count==0)
        {
            var size=sprite.GetFrameRegion()?.Size??texture.GetSize();
            var bounds=new Rect2(sprite.Centered?sprite.Offset-size*.5f:sprite.Offset,size);
            var lattice=new Transform2D(surface.BasisXform(frame.PeriodX),surface.BasisXform(frame.PeriodY),default);
            if(float.IsFinite(lattice.Determinant())&&lattice.Determinant()!=0)
            {
                var inverse=lattice.AffineInverse();
                var geometry=(inverse*surface*logical)*bounds;
                var viewport=CanvasClipPixels(clip);
                // Guard against GPU raster rounding and fractional clip edges.
                var visible=inverse*new Rect2(viewport.X-2,viewport.Y-2,viewport.Width+4,viewport.Height+4);
                var min=visible.Position-geometry.End;
                var max=visible.End-geometry.Position;
                if(float.IsFinite(min.X)&&float.IsFinite(min.Y)&&float.IsFinite(max.X)&&float.IsFinite(max.Y))
                {
                    if(max.X<x0||min.X>x1||max.Y<y0||min.Y>y1)return;
                    x0=(int)MathF.Ceiling(MathF.Max(x0,min.X));x1=(int)MathF.Floor(MathF.Min(x1,max.X));
                    y0=(int)MathF.Ceiling(MathF.Max(y0,min.Y));y1=(int)MathF.Floor(MathF.Min(y1,max.Y));
                }
            }
        }
        // Draw copies at the item's original place in the canvas order, using
        // existing draw commands, geometry and quad batches; never create nodes.
        for(int y=y0;y<=y1;y++)
        {
            var row=logical.Origin+frame.PeriodY*y;
            for(int x=x0;x<=x1;x++)
            {
                var copy=logical with {Origin=row+frame.PeriodX*x};
                PaintNode2D(item,surface*copy,rect,paint,affine,clip,ref activeClip,copy);
            }
        }
    }
}
