using Godot;

namespace Slim2D.Runner;

internal sealed unsafe partial class PlayerHost
{
    private sealed record ScrollDrag(ScrollContainer Owner,bool Vertical,float Offset);
    private ScrollDrag? _barDrag;
    private void Wheel(float x,float y,int horizontal,int vertical,bool shift)
    {
        for(var target=Hit(x,y,true);target is not null;target=target.Parent as Control)
        {
            if(!target.CanProcess())continue;
            if(target is Slider {Editable:true,Scrollable:true} slider&&vertical!=0)
            {
                _focus.Set(slider);slider.Value+=slider.Step*vertical;return;
            }
            if(target is ScrollContainer scroll&&scroll.ScrollWheel(horizontal,vertical,shift))return;
            if(target.MouseFilter==Control.MouseFilterEnum.Stop&&!target.MouseForcePassScrollEvents)return;
        }
    }
    private static UiRect Thumb(ScrollContainer owner,bool vertical,UiRect track)
    {
        var b=vertical?(ScrollBar)owner.GetVScrollBar():owner.GetHScrollBar();
        float length=vertical?track.Height:track.Width;
        float extent=Math.Min(length,Math.Max(8,length*(b.MaxValue>0?(float)Math.Clamp(b.Page/b.MaxValue,0,1):1)));
        float at=b.ScrollLimit>0?(length-extent)*(float)(b.Value/b.ScrollLimit):0;
        return vertical?new(track.X+1,track.Y+at,Math.Max(0,track.Width-2),extent):
            new(track.X+at,track.Y+1,extent,Math.Max(0,track.Height-2));
    }
    private void BeginScrollBar(ScrollContainer owner,float x,float y)
    {
        for(int axis=1;axis>=0;axis--)
        {
            bool vertical=axis==1;
            var b=vertical?(ScrollBar)owner.GetVScrollBar():owner.GetHScrollBar();
            var track=owner.BarRect(vertical);
            if(!b.Visible||!track.Contains(x,y))continue;
            var thumb=Thumb(owner,vertical,track);
            float at=vertical?y:x,top=vertical?thumb.Y:thumb.X;
            if(at>=top&&at<top+(vertical?thumb.Height:thumb.Width))_barDrag=new(owner,vertical,at-top);
            else b.Value+=at<top?-b.Page:b.Page;
            return;
        }
    }
    private void MoveScrollBar(float x,float y)
    {
        if(_barDrag is not {} drag||!drag.Owner.CanProcess()||!drag.Owner.IsVisibleInTree())return;
        var track=drag.Owner.BarRect(drag.Vertical);var thumb=Thumb(drag.Owner,drag.Vertical,track);
        var b=drag.Vertical?(ScrollBar)drag.Owner.GetVScrollBar():drag.Owner.GetHScrollBar();
        float span=drag.Vertical?track.Height-thumb.Height:track.Width-thumb.Width;
        float at=(drag.Vertical?y-track.Y:x-track.X)-drag.Offset;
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
        Gpu.s2_scissor(_gpu,l,top,r-l,bottom-top);
        active=aligned;
        return true;
    }
}
