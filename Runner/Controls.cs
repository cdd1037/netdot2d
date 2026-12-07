using Godot;
using Slim2D.Pack;

namespace Slim2D.Runner;

internal sealed unsafe partial class PlayerHost
{
    private Slider? _drag;
    private long _layoutRevision=-1;
    private void BindCommon(Control control,CommonUiRecord record)
    {
        if(record.Scroll is {} scroll&&control is ScrollContainer sc)
        {
            if(scroll.Horizontal is <0 or >5||scroll.Vertical is <0 or >5||
               !float.IsFinite(scroll.HThickness)||!float.IsFinite(scroll.VThickness))
                throw new InvalidDataException("invalid scroll settings");
            sc.ClipContents=true;
            sc.HorizontalScrollMode=(ScrollContainer.ScrollMode)scroll.Horizontal;
            sc.VerticalScrollMode=(ScrollContainer.ScrollMode)scroll.Vertical;
            sc.ScrollHorizontal=scroll.X;sc.ScrollVertical=scroll.Y;
            sc.FollowFocus=scroll.Follow;sc.ScrollHorizontalByDefault=scroll.HorizontalDefault;
            sc.HThickness=scroll.HThickness;sc.VThickness=scroll.VThickness;
            sc.HSeparation=scroll.HSeparation;sc.VSeparation=scroll.VSeparation;
            sc.GetHScrollBar().CustomStep=scroll.HStep;sc.GetVScrollBar().CustomStep=scroll.VStep;
        }
        if(record.Color is {} c)
        {
            if(c.Length!=4||c.Any(x=>!float.IsFinite(x)))throw new InvalidDataException("invalid control color");
            Color t=new(c[0],c[1],c[2],c[3]);
            if(control is ColorRect rect)rect.Color=t;
            if(control is Panel panel)panel.Background=t;
        }
        if(record.Image is {} i&&control is TextureRect image)
        {
            if(i.Expand is <0 or >1||i.Stretch is <0 or 1 or >5)throw new InvalidDataException("unsupported texture mode");
            image.Texture=_assets.Load(i.Asset);image.ExpandMode=(TextureRect.ExpandModeEnum)i.Expand;
            image.StretchMode=(TextureRect.StretchModeEnum)i.Stretch;image.FlipH=i.FlipH;image.FlipV=i.FlipV;
        }
        if(record.Container is {} ctn)
        {
            if(control is MarginContainer m&&ctn.Margins is [var l,var t,var r,var b])
            {m.MarginLeft=l;m.MarginTop=t;m.MarginRight=r;m.MarginBottom=b;}
            if(control is CenterContainer center)center.UseTopLeft=ctn.TopLeft;
            if(control is GridContainer g){g.Columns=ctn.Columns;g.HSeparation=ctn.HSeparation;g.VSeparation=ctn.VSeparation;}
        }
        if(record.Button is {} btt&&control is Button button)
        {
            button.Text=btt.Text;button.Alignment=(HorizontalAlignment)btt.Alignment;button.Flat=btt.Flat;
            button.Disabled=btt.Disabled;button.ToggleMode=btt.Toggle;
            button.SetPressedNoSignal(btt.Pressed);button.ActionMode=(BaseButton.ActionModeEnum)btt.Action;
        }
        if(record.Range is {} range&&control is Godot.Range value)
        {
            value.MinValue=range.Min;value.MaxValue=range.Max;value.Step=range.Step;value.Page=range.Page;
            value.Rounded=range.Rounded;value.AllowGreater=range.AllowGreater;value.AllowLesser=range.AllowLesser;
            value.SetValueNoSignal(range.Value);
            if(control is Slider s)
            {
                s.Editable=range.Editable;s.Scrollable=range.Scrollable;s.TickCount=Math.Clamp(range.Ticks,0,1024);
                s.TicksOnBorders=range.TicksOnBorders;s.CenterGrabber=range.CenterGrabber;s.GrabberSpan=range.Grabber;
            }
            if(control is ProgressBar p){p.ShowPercentage=range.Percentage;p.FillMode=range.Fill;}
        }
#if SLIM2D_TEXT
        if(record.Caption is {} caption)_text!.BindCaption(control,caption);
#endif
    }
    private Control? Hit(float x,float y,bool wheel=false)
    {
        for(int i=_ordered.Length-1;i>=0;i--)
        {
            if(_ordered[i] is not Control c||c.MouseFilter==Control.MouseFilterEnum.Ignore||!c.IsVisibleInTree()||!c.CanProcess()||!c.HasVisiblePoint(x,y))continue;
            if(wheel)return c;
            for(Control? target=c;target is not null;target=target.Parent as Control)
            {
                if(target.MouseFilter==Control.MouseFilterEnum.Ignore)continue;
                if(target.CanProcess()&&(target is BaseButton or Slider or ScrollContainer))return target;
                if(target.MouseFilter==Control.MouseFilterEnum.Stop)return null;
            }
            return null;
        }
        return null;
    }
    private void Pointer(bool down,float x,float y)
    {
        if(down)
        {
            var hit=Hit(x,y);
            if(hit is ScrollContainer sc)BeginScrollBar(sc,x,y);
            else if(hit is BaseButton {Disabled:false} b)
            {
                _armed=b;_focus.Set(b);b.EmitDown();
            }
            else if(hit is Slider {Editable:true} s)
            {
                _drag=s;_focus.Set(s);s.BeginDrag(x,y);
            }
        }
        else
        {
            var b=_armed;_armed=null;
            if(b is {} button)button.EmitUp(button.IsVisibleInTree()&&button.CanProcess()&&button.HasVisiblePoint(x,y));
            _barDrag=null;
            var slider=_drag;_drag=null;if(slider is {Editable:true})slider.EndDrag();
        }
    }
    private void SliderKey(int key)
    {
        if(_focus.Focused is not Slider {Editable:true} s||!s.IsVisibleInTree()||!s.CanProcess())return;
        const int special=1<<22;
        int move=s.Vertical?(key==special+16?1:key==special+18?-1:0):(key==special+17?1:key==special+15?-1:0);
        if(move!=0)s.Value+=move*s.Step;
    }
    private static Color Grey(float v)=>new(v,v,v);
    private void PaintControl(Control control,Transform2D surface,float* rect,float* paint,float* affine)
    {
        var global=control.GlobalPosition;var size=control.Size;
        var p=_assets.Program("default").Handle;
        void Rect(float x,float y,float w,float h,Color tint,nint texture=0)
        {
            if(w==0||h==0)return;
            rect[0]=global.X+x;rect[1]=global.Y+y;rect[2]=w;rect[3]=h;
            paint[0]=tint.R;paint[1]=tint.G;paint[2]=tint.B;paint[3]=tint.A;
            affine[0]=surface.X.X;affine[1]=surface.X.Y;affine[2]=surface.Y.X;affine[3]=surface.Y.Y;
            affine[4]=surface.Origin.X;affine[5]=surface.Origin.Y;
            Gpu.s2_draw_affine(_gpu,p,texture==0?_white:texture,rect,paint,affine);
        }
        switch(control)
        {
            case ScrollContainer sc:
                for(int axis=0;axis<2;axis++)
                {
                    bool vertical=axis==1;
                    var bar=vertical?(ScrollBar)sc.GetVScrollBar():sc.GetHScrollBar();
                    if(!bar.Visible)continue;
                    var track=sc.BarRect(vertical);
                    var thumb=Thumb(sc,vertical,track);
                    Rect(track.X-global.X,track.Y-global.Y,track.Width,track.Height,Grey(.18f));
                    Rect(thumb.X-global.X,thumb.Y-global.Y,thumb.Width,thumb.Height,Grey(.65f));
                }
                break;
            case ColorRect color:Rect(0,0,size.X,size.Y,color.Color);break;
            case Panel panel:Rect(0,0,size.X,size.Y,panel.Background);break;
            case TextureRect {Texture:{} tex} image:
                float w=size.X,h=size.Y,x=0,y=0;
                switch(image.StretchMode)
                {
                    case TextureRect.StretchModeEnum.Keep:
                    case TextureRect.StretchModeEnum.KeepCentered:
                        w=tex.GetWidth();h=tex.GetHeight();break;
                    case TextureRect.StretchModeEnum.KeepAspect:
                    case TextureRect.StretchModeEnum.KeepAspectCentered:
                        w=(int)(tex.GetWidth()*h/tex.GetHeight());h=(int)h;
                        if(w>size.X){w=(int)size.X;h=(int)(tex.GetHeight()*w/tex.GetWidth());}break;
                }
                if(image.StretchMode is TextureRect.StretchModeEnum.KeepCentered or TextureRect.StretchModeEnum.KeepAspectCentered)
                {x=(size.X-w)/2;y=(size.Y-h)/2;}
                Rect(x+(image.FlipH?w:0),y+(image.FlipV?h:0),image.FlipH?-w:w,image.FlipV?-h:h,Colors.White,_assets.Get(tex));break;
            case Button b:
                if(!b.Flat||b.HasFocus()||b.ButtonPressed)
                    Rect(0,0,size.X,size.Y,Grey((b.Disabled?35f:b==_armed||b==_keyArmed||b.ButtonPressed?90f:b.HasFocus()?75f:50f)/255f));
                if(b is CheckBox)
                {
                    Rect(3,(size.Y-14)/2,14,14,Grey(.45f));
                    Rect(5,(size.Y-10)/2,10,10,b.ButtonPressed?new(.36f,.75f,.44f):Grey(.18f));
                }
                else if(b is CheckButton)
                {
                    Rect(size.X-26,(size.Y-12)/2,23,12,b.ButtonPressed?new(.28f,.56f,.37f):Grey(.33f));
                    Rect(size.X-(b.ButtonPressed?13:24),(size.Y-8)/2,8,8,Grey(.83f));
                }
                break;
            case Slider s:
                float span=s.Vertical?size.Y:size.X;
                float cross=s.Vertical?size.X:size.Y;
                float handle=Math.Min(span,s.GrabberSpan);
                float knob=(float)(s.Vertical?1-s.Ratio:s.Ratio);
                float mark=s.CenterGrabber?knob*span:knob*(span-handle)+handle/2;
                void Slide(float at,float across,float length,float thickness,Color tint)
                {
                    if(s.Vertical)Rect(across,at,thickness,length,tint);
                    else Rect(at,across,length,thickness,tint);
                }
                Slide(0,(cross-5)/2,span,5,Grey(.21f));
                Slide(s.Vertical?mark:0,(cross-5)/2,s.Vertical?span-mark:mark,5,new(.30f,.59f,.80f));
                if(s.TickCount>1)
                    for(int i=s.TicksOnBorders?0:1;i<s.TickCount-(s.TicksOnBorders?0:1);i++)
                        Slide(i*span/(s.TickCount-1),cross-4,1,3,Grey(.64f));
                Slide(mark-handle/2,0,handle,cross,Grey(s.Editable?s.HasFocus()?.86f:.69f:.43f));
                break;
            case ProgressBar progress:
                Rect(0,0,size.X,size.Y,Grey(.21f));
                var ratio=(float)progress.Ratio;
                var fill=new Color(.30f,.59f,.80f);
                if(progress.FillMode==1)Rect(size.X*(1-ratio),0,size.X*ratio,size.Y,fill);
                else if(progress.FillMode==2)Rect(0,0,size.X,size.Y*ratio,fill);
                else if(progress.FillMode==3)Rect(0,size.Y*(1-ratio),size.X,size.Y*ratio,fill);
                else Rect(0,0,size.X*ratio,size.Y,fill);
                break;
        }
#if SLIM2D_TEXT
        if(_text is {} text)
        {
            var (handle,tint)=text.Get(control);
            if(handle!=0&&tint is {} c)Rect(0,0,MathF.Ceiling(size.X),MathF.Ceiling(size.Y),new(c[0],c[1],c[2],c[3]),handle);
        }
#endif
    }
}
