using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private readonly record struct ScrollPress(ScrollBar Bar,ScrollContainer? Owner,ScrollPart Part,float Pointer,double Value);

    private static Vector2 ScrollOrigin(ScrollContainer owner,bool vertical)
    {
        var bounds=owner.BarRect(vertical);
        return new Vector2(bounds.X,bounds.Y)-owner.GlobalPosition;
    }

    private static Vector2 ScrollPoint(ScrollBar bar,ScrollContainer? owner,Vector2 point)=>
        owner is null?bar.CanvasToLocal(point):owner.CanvasToLocal(point)-ScrollOrigin(owner,bar.Vertical);

    private bool BeginScrollPart(ScrollBar bar,ScrollContainer? owner,Vector2 point)
    {
        var part=bar.PartAt(point);
        if(part==ScrollPart.None)return false;
        if(part==ScrollPart.Grab)
        {
            Gesture.Scroll=new(bar,owner,part,bar.Axis(point),bar.Value);
            owner?.BeginScrollGesture();
        }
        else
        {
            if(part is ScrollPart.Decrement or ScrollPart.Increment)
                Gesture.Scroll=new(bar,owner,part,bar.Axis(point),bar.Value);
            var previous=bar.Value;
            bar.Value+=bar.StepFor(part);
            if(owner is not null&&bar.Value!=previous)
            {
                owner.BeginScrollGesture();owner.EndScrollGesture();
            }
        }
        return true;
    }

    private static bool MoveStandaloneKey(ScrollBar bar,InputEventKey key)
    {
        if(key.IsActionPressed("ui_home",allowEcho:true,exactMatch:true)){bar.Value=bar.MinValue;return true;}
        if(key.IsActionPressed("ui_end",allowEcho:true,exactMatch:true)){bar.Value=bar.ScrollLimit;return true;}
        int direction=key.IsActionPressed(bar.Vertical?"ui_up":"ui_left",allowEcho:true,exactMatch:true)?-1:
            key.IsActionPressed(bar.Vertical?"ui_down":"ui_right",allowEcho:true,exactMatch:true)?1:0;
        if(direction==0)return false;
        bar.Value+=direction*(bar.CustomStep>=0?bar.CustomStep:bar.Step);return true;
    }
    private bool BeginStandaloneBar(ScrollBar bar,Vector2 point)=>
        BeginScrollPart(bar,null,ScrollPoint(bar,null,point));

    private bool Wheel(Control target,InputEventMouseButton @event)
    {
        double vertical=@event.ButtonIndex switch {MouseButton.WheelUp=>@event.Factor,MouseButton.WheelDown=>-@event.Factor,_=>0};
        double horizontal=@event.ButtonIndex switch {MouseButton.WheelRight=>@event.Factor,MouseButton.WheelLeft=>-@event.Factor,_=>0};
        if(target is Slider {Editable:true,Scrollable:true} slider&&vertical!=0)
        {
            slider.Value+=slider.Step*vertical;return true;
        }
        if(target is ScrollBar bar&&vertical!=0)
        {
            double span=bar.MaxValue-bar.MinValue;
            double amount=bar.Page!=0?bar.Page/8:span/16;
            bar.Value-=Math.Sign(vertical)*Math.Max(Math.Abs(vertical)*amount,bar.Step);
            return true;
        }
        return target is ScrollContainer scroll&&scroll.ScrollWheel(horizontal,vertical,@event.ShiftPressed);
    }
    private bool BeginScrollBar(ScrollContainer owner,Vector2 point)
    {
        for(int axis=1;axis>=0;axis--)
        {
            var bar=axis==1?(ScrollBar)owner.GetVScrollBar():owner.GetHScrollBar();
            if(bar.Visible&&BeginScrollPart(bar,owner,ScrollPoint(bar,owner,point)))return true;
        }
        return false;
    }
    private void MoveScrollBar(Vector2 point)
    {
        if(Gesture.Scroll is not {Part:ScrollPart.Grab} press)return;
        Control target=press.Owner is {} owner?owner:press.Bar;
        var bar=press.Bar;
        if(!target.CanProcess()||!target.IsVisibleInTree()||!bar.Visible||bar.TrackArea<=0)return;
        float at=bar.Axis(ScrollPoint(bar,press.Owner,point));
        bar.Value=press.Value+(at-press.Pointer)*(bar.MaxValue-bar.MinValue)/bar.TrackArea;
    }
    private bool SetClip(UiRect? logical,ref UiRect? active)
    {
        var pixels=CanvasClipPixels(logical);
        if(_clipGroupPixels is {} group)
        {
            pixels=pixels.Intersect(group);
            pixels=new(pixels.X-group.X,pixels.Y-group.Y,pixels.Width,pixels.Height);
        }
        if(pixels.Empty)return false;
        static int Pixel(float t)=>(int)MathF.Ceiling(t-.5f);
        int l=Pixel(pixels.X),top=Pixel(pixels.Y),r=Pixel(pixels.Right),bottom=Pixel(pixels.Bottom);
        if(r<=l||bottom<=top)return false;
        var aligned=new UiRect(l,top,r-l,bottom-top);
        if(active==aligned)return true;
        FlushCanvasQuads();
        Gpu.s2_scissor(_gpu,l,top,r-l,bottom-top);
        active=aligned;
        return true;
    }
    private UiRect CanvasClipPixels(UiRect? logical)
    {
        UiRect canvas=new(_surface.X,_surface.Y,_surface.Width,_surface.Height);
        if(_gpu==_rootGpu)canvas=canvas.Intersect(new(0,0,_width,_height));
        return logical is {} clip
            ?canvas.Intersect(new(_surface.X+clip.X*_surface.ScaleX,_surface.Y+clip.Y*_surface.ScaleY,
                clip.Width*_surface.ScaleX,clip.Height*_surface.ScaleY))
            :canvas;
    }
}
