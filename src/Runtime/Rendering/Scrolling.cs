using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private sealed record ScrollDrag(ScrollContainer Owner,bool Vertical,float Offset,float Pointer,double Value);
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
        if(pos<bar.ArrowLength(false))bar.Value-=step;
        else if(pos>bar.Axis(bar.Size)-bar.ArrowLength(true))bar.Value+=step;
        else if(pos<bar.GrabberStart)bar.Value-=page;
        else if(pos>=bar.GrabberStart+bar.GrabberLength)bar.Value+=page;
        else _standaloneDrag=new(bar,pos,bar.Value);
        return true;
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
    private static UiRect Thumb(ScrollContainer owner,bool vertical,UiRect track)
    {
        var b=vertical?(ScrollBar)owner.GetVScrollBar():owner.GetHScrollBar();
        float length=vertical?track.Height:track.Width;
        if(b.StyleOverride("scroll") is not null)
        {
            float travel=b.ThemedTravel(length);
            float offset=b.ScrollMargin+travel*(float)b.Ratio;
            float size=b.MaxValue>b.MinValue?b.GrabberMinimum+travel*(float)Math.Clamp(b.Page/(b.MaxValue-b.MinValue),0,1):0;
            int inset=b.CrossPadding(false),padding=inset+b.CrossPadding(true);
            return vertical?new(track.X+inset,track.Y+offset,Math.Max(0,track.Width-padding),size):
                new(track.X+offset,track.Y+inset,size,Math.Max(0,track.Height-padding));
        }
        float extent=Math.Min(length,Math.Max(8,length*(b.MaxValue>0?(float)Math.Clamp(b.Page/b.MaxValue,0,1):1)));
        float at=b.ScrollLimit>0?(length-extent)*(float)(b.Value/b.ScrollLimit):0;
        return vertical?new(track.X+1,track.Y+at,Math.Max(0,track.Width-2),extent):
            new(track.X+at,track.Y+1,extent,Math.Max(0,track.Height-2));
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
            var thumb=Thumb(owner,vertical,track);
            float at=vertical?y:x,top=vertical?thumb.Y:thumb.X;
            if(at>=top&&at<top+(vertical?thumb.Height:thumb.Width))
            {_barDrag=new(owner,vertical,at-top,at,b.Value);owner.BeginScrollGesture();}
            else
            {
                var before=b.Value;b.Value+=at<top?-b.Page:b.Page;
                if(b.Value!=before){owner.BeginScrollGesture();owner.EndScrollGesture();}
            }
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
        var track=drag.Owner.BarRect(drag.Vertical);var thumb=Thumb(drag.Owner,drag.Vertical,track);
        var b=drag.Vertical?(ScrollBar)drag.Owner.GetVScrollBar():drag.Owner.GetHScrollBar();
        float span=drag.Vertical?track.Height-thumb.Height:track.Width-thumb.Width;
        var pos=drag.Owner.CanvasToLocal(new(x,y))+drag.Owner.GlobalPosition;
        if(b.StyleOverride("scroll") is not null)
        {
            float travel=b.ThemedTravel(drag.Vertical?track.Height:track.Width);
            if(travel>0)b.Value=drag.Value+((drag.Vertical?pos.Y:pos.X)-drag.Pointer)*(b.MaxValue-b.MinValue)/travel;
            return;
        }
        float at=(drag.Vertical?pos.Y-track.Y:pos.X)-drag.Offset;
        if(span>0)b.Value=Math.Clamp(at/span,0,1)*b.ScrollLimit;
    }
    private bool SetClip(UiRect? logical,ref UiRect? active)
    {
        UiRect canvas=new(_surface.X,_surface.Y,_surface.Width,_surface.Height);
        UiRect pixels=canvas;
        if(logical is {} clip)
            pixels=canvas.Intersect(new(_surface.X+clip.X*_surface.ScaleX,_surface.Y+clip.Y*_surface.ScaleY,
                clip.Width*_surface.ScaleX,clip.Height*_surface.ScaleY));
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
}
