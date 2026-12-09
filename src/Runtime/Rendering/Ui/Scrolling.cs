using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private sealed record ScrollDrag(ScrollContainer Owner,bool Vertical,float Pointer,double Value);
    private ScrollDrag? _barDrag;
    private sealed record StandaloneDrag(ScrollBar Bar,float Pointer,double Value);
    private StandaloneDrag? _standaloneDrag;
    private static bool MoveStandaloneKey(ScrollBar bar,Godot.Key key)
    {
        if(key==Godot.Key.Home){bar.Value=bar.MinValue;return true;}
        if(key==Godot.Key.End){bar.Value=bar.ScrollLimit;return true;}
        int direction=key==(bar.Vertical?Godot.Key.Up:Godot.Key.Left)?-1:
            key==(bar.Vertical?Godot.Key.Down:Godot.Key.Right)?1:0;
        if(direction==0)return false;
        bar.Value+=direction*(bar.CustomStep>=0?bar.CustomStep:bar.Step);return true;
    }
    private bool BeginStandaloneBar(ScrollBar bar,Vector2 point)
    {
        float pos=bar.Axis(bar.CanvasToLocal(point));
        double step=bar.CustomStep>=0?bar.CustomStep:bar.Step;
        double page=bar.Page>0?bar.Page:(bar.MaxValue-bar.MinValue)/16;
        if(ScrollStep(bar,pos,step,page) is {} change)bar.Value+=change;
        else _standaloneDrag=new(bar,pos,bar.Value);
        return true;
    }
    private static double? ScrollStep(ScrollBar bar,float pos,double step,double page)
    {
        if(pos<bar.ArrowLength(false))return -step;
        if(pos>=bar.Axis(bar.Size)-bar.ArrowLength(true))return step;
        if(pos<bar.GrabberStart)return -page;
        if(pos>=bar.GrabberStart+bar.GrabberLength)return page;
        return null;
    }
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
    private bool BeginScrollBar(ScrollContainer owner,float x,float y)
    {
        var position=owner.CanvasToLocal(new(x,y))+owner.GlobalPosition;
        x=position.X;y=position.Y;
        for(int axis=1;axis>=0;axis--)
        {
            bool vertical=axis==1;
            var b=vertical?(ScrollBar)owner.GetVScrollBar():owner.GetHScrollBar();
            var track=owner.BarRect(vertical);
            if(!b.Visible||!track.Contains(x,y))continue;
            float at=vertical?y-track.Y:x-track.X;
            double step=b.CustomStep>=0?b.CustomStep:b.Step;
            double page=b.Page>0?b.Page:(b.MaxValue-b.MinValue)/16;
            if(ScrollStep(b,at,step,page) is {} change)
            {
                var before=b.Value;b.Value+=change;
                if(b.Value!=before){owner.BeginScrollGesture();owner.EndScrollGesture();}
            }
            else{_barDrag=new(owner,vertical,at,b.Value);owner.BeginScrollGesture();}
            return true;
        }
        return false;
    }
    private void MoveScrollBar(float x,float y)
    {
        if(_standaloneDrag is {} standalone&&standalone.Bar.CanProcess()&&standalone.Bar.IsVisibleInTree())
        {
            var bar=standalone.Bar;
            if(bar.TrackArea>0)
                bar.Value=standalone.Value+(bar.Axis(bar.CanvasToLocal(new(x,y)))-standalone.Pointer)*(bar.MaxValue-bar.MinValue)/bar.TrackArea;
        }
        if(_barDrag is not {} drag||!drag.Owner.CanProcess()||!drag.Owner.IsVisibleInTree())return;
        var track=drag.Owner.BarRect(drag.Vertical);
        var b=drag.Vertical?(ScrollBar)drag.Owner.GetVScrollBar():drag.Owner.GetHScrollBar();
        var pos=drag.Owner.CanvasToLocal(new(x,y))+drag.Owner.GlobalPosition;
        if(b.TrackArea>0)
            b.Value=drag.Value+((drag.Vertical?pos.Y-track.Y:pos.X-track.X)-drag.Pointer)*(b.MaxValue-b.MinValue)/b.TrackArea;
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
        return logical is {} clip
            ?canvas.Intersect(new(_surface.X+clip.X*_surface.ScaleX,_surface.Y+clip.Y*_surface.ScaleY,
                clip.Width*_surface.ScaleX,clip.Height*_surface.ScaleY))
            :canvas;
    }
}
