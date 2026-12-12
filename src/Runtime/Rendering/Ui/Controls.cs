using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private static Vector2 FitSliderIcon(Texture2D icon,int max)
    {
        var size=icon.GetSize();
        float extent=MathF.Max(size.X,size.Y);
        if(max>0&&extent>max)size*=max/extent;
        return new(MathF.Round(size.X,MidpointRounding.AwayFromZero),MathF.Round(size.Y,MidpointRounding.AwayFromZero));
    }
    private readonly bool _forceSplitTextureTiles=Environment.GetEnvironmentVariable("NETDOT2D_FORCE_SPLIT_TEXTURE_TILES")=="1";
    private static Color Grey(float v)=>new(v,v,v);
    private void PaintControl(Control control,Transform2D surface,float* rect,float* paint,float* affine)
    {
        var global=control.GlobalPosition;var size=control.Size;
        var p=CanvasPipeline(control,paint);
        var modulation=control.ResolveModulation();
        void Rect(float x,float y,float w,float h,Color tint,nint texture=0,Texture2D? viewTexture=null,Rect2? source=null,bool clipUv=false,bool repeat=false,CanvasItem.TextureRepeatEnum repeatOverride=default)
        {
            if(w==0||h==0)return;
            rect[0]=x;rect[1]=y;rect[2]=w;rect[3]=h;
            SetTint(paint,tint*modulation);
            WriteAffine(surface,affine);
            if(viewTexture is null)DrawAffine(p,control,texture==0?_white:texture,rect,paint,affine);
            else SubmitTexture(p,control,viewTexture,source,clipUv,rect,paint,affine,repeat,repeatOverride);
        }
        void PaintRepeated(Texture2D texture,Vector2 sourceSize,bool flipH,bool flipV,bool flipWhole=false)
        {
            if(sourceSize.X<=0||sourceSize.Y<=0||size.X<=0||size.Y<=0)return;
            // A flipped TextureButton reflects the whole strip, including any partial tile.
            // Keep TextureRect's existing per-tile flip phase.
            if(!_forceSplitTextureTiles&&texture is not (AtlasTexture or ViewportTexture)&&
                control.ResolveMaterial() is not ShaderMaterial)
            {
                Rect(flipH?size.X:0,flipV?size.Y:0,flipH?-size.X:size.X,flipV?-size.Y:size.Y,Colors.White,
                    viewTexture:texture,source:new Rect2(new(flipH&&!flipWhole?-size.X:0,flipV&&!flipWhole?-size.Y:0),size),repeat:true);
                return;
            }
            int nx=(int)MathF.Ceiling(size.X/sourceSize.X),ny=(int)MathF.Ceiling(size.Y/sourceSize.Y);
            if(nx<=0||ny<=0||(long)nx*ny>65536)return;
            for(int iy=0;iy<ny;iy++)for(int ix=0;ix<nx;ix++)
            {
                var pos=new Vector2(ix*sourceSize.X,iy*sourceSize.Y);
                var tile=new Vector2(MathF.Min(sourceSize.X,size.X-pos.X),MathF.Min(sourceSize.Y,size.Y-pos.Y));
                var source=new Rect2(new(flipH&&!flipWhole?sourceSize.X-tile.X:0,flipV&&!flipWhole?sourceSize.Y-tile.Y:0),tile);
                float x=flipH?(flipWhole?size.X-pos.X:pos.X+tile.X):pos.X;
                float y=flipV?(flipWhole?size.Y-pos.Y:pos.Y+tile.Y):pos.Y;
                float w=flipH?-tile.X:tile.X,h=flipV?-tile.Y:tile.Y;
                Rect(x,y,w,h,Colors.White,viewTexture:texture,source:source);
            }
        }
        void PaintBox(StyleBox box,Rect2 destination)
        {
            var pos=destination.Position;var extent=destination.Size;
            if(!destination.HasArea())return;
            switch(box)
            {
                case StyleBoxFlat fill:
                    if(CanDrawRounded(control,fill))
                    {
                        var origin=surface*(pos+fill.ExpandedOffset);
                        float* origins=stackalloc float[2]{origin.X,origin.Y};
                        WriteAffine(surface,affine);
                        DrawRounded(control,fill,extent,surface,origins,1,affine);
                        break;
                    }
                    if(fill.ShadowSize>0&&fill.ShadowColor.A>0)
                    {
                        // A bounded soft-edge approximation for the otherwise flat style renderer.
                        int layers=Math.Clamp(fill.ShadowSize,1,8);
                        var tint=fill.ShadowColor;
                        var topLeft=pos+fill.ExpandedOffset+fill.ShadowOffset;
                        var bounds=extent+new Vector2(fill.ExpandMarginLeft+fill.ExpandMarginRight,fill.ExpandMarginTop+fill.ExpandMarginBottom);
                        for(int i=layers;i>0;i--)
                        {
                            float spread=(float)(i*fill.ShadowSize)/layers;
                            Rect(topLeft.X-spread,topLeft.Y-spread,bounds.X+2*spread,bounds.Y+2*spread,
                                new Color(tint.R,tint.G,tint.B,1-MathF.Pow(1-tint.A,1f/layers)));
                        }
                    }
                    var at=pos+fill.ExpandedOffset;
                    foreach(var piece in fill.GetPieces(extent))
                    {
                        var tint=piece.Border?fill.BorderColor:fill.BgColor;
                        tint=tint with {A=tint.A*piece.Coverage};
                    if(tint.A>0&&(piece.Border||fill.DrawCenter))
                            Rect(at.X+piece.Rect.Position.X,at.Y+piece.Rect.Position.Y,piece.Rect.Size.X,piece.Rect.Size.Y,tint);
                    }
                    break;
                case StyleBoxTexture textureBox:
                    if(textureBox.GetNinePatch(destination) is {} patch&&
                        PaintNinePatch(control,patch,textureBox.ModulateColor*modulation,surface))break;
                    var (image,regions)=textureBox.SliceRegions(destination);
                    if(image is not null)
                        foreach(var slice in regions)
                            Rect(slice.Target.Position.X,slice.Target.Position.Y,slice.Target.Size.X,slice.Target.Size.Y,
                                textureBox.ModulateColor,viewTexture:image,source:slice.Source);
                    break;
                case StyleBoxEmpty:break;
                default:
                    box.DrawCustom(control,destination,(texture,draw,source,tint,clip,repeat)=>
                        Rect(draw.Position.X,draw.Position.Y,draw.Size.X,draw.Size.Y,tint,viewTexture:texture,source:source,clipUv:clip,repeatOverride:repeat),
                        (draw,tint)=>Rect(draw.Position.X,draw.Position.Y,draw.Size.X,draw.Size.Y,tint));
                    break;
            }
        }
        void PaintScrollBar(ScrollBar bar,Vector2 origin,bool pressed,bool hot)
        {
            Rect2 Move(Rect2 r)=>new(r.Position+origin,r.Size);
            var track=bar.TrackRect;
            PaintBox(bar.TrackStyle,Move(track));
            PaintBox(bar.GrabStyle(pressed,hot),Move(bar.GrabberRect));
            if(bar.FindThemeIcon("decrement") is {} dec&&bar.ArrowLength(false)>0)
                Rect(origin.X,origin.Y,dec.GetWidth(),dec.GetHeight(),Colors.White,viewTexture:dec);
            if(bar.FindThemeIcon("increment") is {} inc&&bar.ArrowLength(true)>0)
            {
                var end=bar.Vertical?new Vector2(0,track.End.Y):new Vector2(track.End.X,0);
                Rect(origin.X+end.X,origin.Y+end.Y,inc.GetWidth(),inc.GetHeight(),Colors.White,viewTexture:inc);
            }
        }
        static string ButtonState(BaseButton b)=>b.GetDrawMode() switch
        {
            BaseButton.DrawMode.Disabled=>"disabled",
            BaseButton.DrawMode.Pressed=>"pressed",
            BaseButton.DrawMode.Hover=>"hover",
            BaseButton.DrawMode.HoverPressed=>"hover_pressed",
            _=>"normal"
        };
        switch(control)
        {
            case Label {NormalStyle:{} labelStyle}:
                PaintBox(labelStyle,new(default,size));
                break;
            case ScrollContainer sc:
                for(int axis=0;axis<2;axis++)
                {
                    bool vertical=axis==1;
                    var bar=vertical?(ScrollBar)sc.GetVScrollBar():sc.GetHScrollBar();
                    if(!bar.Visible)continue;
                    var track=sc.BarRect(vertical);
                    var origin=new Vector2(track.X-global.X,track.Y-global.Y);
                    bool pressed=_barDrag is {} drag&&drag.Owner==sc&&drag.Vertical==vertical;
                    bool hot=_hoverWindowPoint is {} cursor&&bar.TrackRect.HasPoint(sc.CanvasToLocal(WindowToCanvas(cursor))-origin);
                    PaintScrollBar(bar,origin,pressed,hot);
                }
                break;
            case ScrollBar standalone:
                PaintScrollBar(standalone,Vector2.Zero,standalone==_standaloneDrag?.Bar,
                    standalone.IsHovered()&&_hoverWindowPoint is {} pointer&&
                    standalone.TrackRect.HasPoint(standalone.CanvasToLocal(WindowToCanvas(pointer))));
                break;
            case WindowFrame frame:
                if(frame.Window.FrameStyle is {} windowStyle)PaintBox(windowStyle,new(Vector2.Zero,size));
                else
                {
                    if(!frame.Window.TransparentBg)Rect(0,0,size.X,size.Y,new Color(.10f,.12f,.16f));
                    if(frame.Window.FrameHeaderHeight is >0 and var titleHeight)
                        Rect(0,-titleHeight,size.X,titleHeight,new Color(.20f,.22f,.28f));
                }
                break;
            case SubViewportContainer {ChildViewport:{} viewport} container:
                var viewportSize=container.Stretch?container.Size:viewport.GetTexture().GetSize();
                Rect(0,0,viewportSize.X,viewportSize.Y,Colors.White,viewTexture:viewport.GetTexture());
                break;
            case ColorRect color:Rect(0,0,size.X,size.Y,color.Color);break;
            case PanelContainer container:PaintBox(container.Style,new(Vector2.Zero,size));break;
            case Panel panel:
                if(panel.FindStyleBox("panel") is {} panelStyle)PaintBox(panelStyle,new(Vector2.Zero,size));
                else Rect(0,0,size.X,size.Y,panel.Background);
                break;
            case TextureRect {Texture:{} tex} image:
                if(image.StretchMode==TextureRect.StretchModeEnum.Tile)
                {PaintRepeated(tex,tex.GetSize(),image.FlipH,image.FlipV);break;}
                float w=size.X,h=size.Y,x=0,y=0;
                switch(image.StretchMode)
                {
                    case TextureRect.StretchModeEnum.KeepAspectCovered:
                        float cover=MathF.Max(size.X/tex.GetWidth(),size.Y/tex.GetHeight());
                        if(cover<=0)break;
                        var covered=size/cover;
                        var crop=new Rect2((tex.GetSize()-covered)/2,covered);
                        Rect(image.FlipH?size.X:0,image.FlipV?size.Y:0,image.FlipH?-size.X:size.X,image.FlipV?-size.Y:size.Y,
                            Colors.White,viewTexture:tex,source:crop);break;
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
                if(image.StretchMode==TextureRect.StretchModeEnum.KeepAspectCovered)break;
                Rect(x+(image.FlipH?w:0),y+(image.FlipV?h:0),image.FlipH?-w:w,image.FlipV?-h:h,Colors.White,viewTexture:tex);break;
            case TextureButton picture:
                var draw=picture.TextureFor(ButtonState(picture));
                var overlay=picture.HasVisibleFocus()?picture.TextureFocused:null;
                var reference=draw??overlay;
                if(reference is not null)
                {
                    var imageSize=reference.GetSize();
                    if(imageSize.X<=0||imageSize.Y<=0)break;
                    Vector2 start=default,extent=imageSize;
                    Rect2? region=null;
                    switch(picture.StretchMode)
                    {
                        case TextureButton.StretchModeEnum.Tile:
                            // Godot tiles the button face, but draws the focus layer once over the whole box.
                            // AtlasTexture.draw_rect ignores the tile flag for this control.
                            if(draw is AtlasTexture)PaintTile(draw,default,size,null);
                            else if(draw is not null)PaintRepeated(draw,imageSize,picture.FlipH,picture.FlipV,flipWhole:true);
                            PaintTile(overlay,default,size,null);
                            break;
                        case TextureButton.StretchModeEnum.Scale:extent=size;break;
                        case TextureButton.StretchModeEnum.KeepCentered:start=(size-imageSize)/2;break;
                        case TextureButton.StretchModeEnum.KeepAspect:
                        case TextureButton.StretchModeEnum.KeepAspectCentered:
                            extent=imageSize*MathF.Min(size.X/imageSize.X,size.Y/imageSize.Y);
                            if(picture.StretchMode==TextureButton.StretchModeEnum.KeepAspectCentered)start=(size-extent)/2;
                            break;
                        case TextureButton.StretchModeEnum.KeepAspectCovered:
                            extent=size;
                            float scale=MathF.Max(size.X/imageSize.X,size.Y/imageSize.Y);
                            if(scale>0){var cropped=size/scale;region=new((imageSize-cropped)/2,cropped);}
                            break;
                    }
                    if(picture.StretchMode!=TextureButton.StretchModeEnum.Tile)
                    {PaintTile(draw,start,extent,region);PaintTile(overlay,start,extent,region);}
                }
                void PaintTile(Texture2D? texture,Vector2 pos,Vector2 imageSize,Rect2? src)
                {
                    if(texture is null||imageSize.X<=0||imageSize.Y<=0)return;
                    Rect(pos.X+(picture.FlipH?imageSize.X:0),pos.Y+(picture.FlipV?imageSize.Y:0),
                        picture.FlipH?-imageSize.X:imageSize.X,picture.FlipV?-imageSize.Y:imageSize.Y,Colors.White,viewTexture:texture,source:src);
                }
                break;
            case Button b:
            {
                string state=ButtonState(b);
                var style=b.CurrentButtonStyle;
                var focus=b.HasVisibleFocus()?b.StyleOverride("focus"):null;
                if(!b.Flat&&style is not null)PaintBox(style,new(Vector2.Zero,size));
                else if(style is null&&(!b.Flat||b.HasVisibleFocus()||b.ButtonPressed))
                    Rect(0,0,size.X,size.Y,Grey((b.Disabled?35f:b==_armed||b==_keyArmed||b.ButtonPressed?90f:b.HasVisibleFocus()?75f:50f)/255f));
                if(focus is not null)PaintBox(focus,new(Vector2.Zero,size));
                if(b.Icon is {} icon)
                {
                    var content=b.ButtonContentArea(Vector2.Zero);
                    var offset=content.Position;
                    var available=content.Size;
                    var fit=b.FitIcon(available);
                    if(fit.X>0&&fit.Y>0)
                    {
                        float ix=b.IconAlignment switch
                        {
                            HorizontalAlignment.Center=>(available.X-fit.X)/2,
                            HorizontalAlignment.Right=>available.X-fit.X,
                            _=>0
                        };
                        var tint=b.IconTint(state=="normal"&&b.HasVisibleFocus()?"focus":state);
                        Rect(MathF.Floor(offset.X+ix),MathF.Floor(offset.Y+(available.Y-fit.Y)/2),fit.X,fit.Y,tint,viewTexture:icon);
                    }
                }
                if(b is CheckBox or CheckButton&&b.IndicatorIcon(b.ButtonPressed) is {} symbol)
                {
                    var indicator=b.IndicatorSize;
                    var normal=b.StyleOverride("normal");
                    bool box=b is CheckBox;
                    float indicatorX=box?normal?.GetMargin(Side.Left)??0:size.X-indicator.X-(normal?.GetMargin(Side.Right)??0);
                    float indicatorY=(size.Y-indicator.Y)/2;
                    if(box)indicatorY=(int)indicatorY;
                    indicatorY+=b.GetThemeConstant("check_v_offset");
                    string prefix=box?"checkbox_":"button_";
                    var tint=b.FindThemeColor(prefix+(b.ButtonPressed?"checked_color":"unchecked_color"))??Colors.White;
                    var fit=b.FitIndicator(symbol.GetSize());
                    Rect(indicatorX,indicatorY,fit.X,fit.Y,tint,viewTexture:symbol);
                }
                else if(b is CheckBox)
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
            }
            case Slider s:
            {
                bool highlighted=s.Editable&&(s.IsHovered()||s.HasFocus()||s==_drag);
                if(s.FindStyleBox("slider") is {} trackStyle&&s.GrabberIcon(highlighted) is {} grabber)
                {
                    bool vertical=s.Vertical;
                    int along=(int)(vertical?size.Y:size.X),across=(int)(vertical?size.X:size.Y);
                    var trackSize=trackStyle.GetMinimumSize();
                    int thickness=(int)(vertical?trackSize.X:trackSize.Y);
                    var grabSize=FitSliderIcon(grabber,s.GetThemeConstant("grabber_max_size"));
                    int grabAxis=(int)(vertical?grabSize.Y:grabSize.X),grabCross=(int)(vertical?grabSize.X:grabSize.Y);
                    int half=grabAxis/2,shift=s.CenterGrabber?half:0,area=along-(s.CenterGrabber?0:grabAxis);
                    double sliderRatio=s.Ratio;
                    int start=(across-thickness)/2;
                    Rect2 Along(int at,int crossAt,int length,int wide)=>vertical?
                        new(crossAt,at,wide,length):new(at,crossAt,length,wide);
                    PaintBox(trackStyle,Along(0,vertical?across/2-thickness/2:start,along,thickness));
                    var fillStyle=(highlighted?s.FindStyleBox("grabber_area_highlight"):null)??s.FindStyleBox("grabber_area");
                    if(fillStyle is not null)
                    {
                        double length=area*sliderRatio+half-shift;
                        int end=vertical?(int)Math.Round(length,MidpointRounding.AwayFromZero):(int)length;
                        int at=vertical?(int)Math.Round(along-length,MidpointRounding.AwayFromZero):0;
                        PaintBox(fillStyle,Along(at,start,end,thickness));
                    }
                    if(s.TickCount>1&&s.FindThemeIcon("tick") is {} tick)
                    {
                        var dim=FitSliderIcon(tick,s.GetThemeConstant("tick_max_size"));
                        int axis=(int)(vertical?dim.Y:dim.X),crossSize=(int)(vertical?dim.X:dim.Y);
                        int offset=s.GetThemeConstant("tick_offset");
                        for(int i=s.TicksOnBorders?0:1;i<s.TickCount-(s.TicksOnBorders?0:1);i++)
                        {
                            int at=(int)(i*(double)area/(s.TickCount-1)+(grabAxis-axis)/2-shift);
                            if(s.TicksPosition is Slider.TickPosition.BottomRight or Slider.TickPosition.Both)Tick(start+thickness+offset,crossSize);
                            if(s.TicksPosition is Slider.TickPosition.TopLeft or Slider.TickPosition.Both)Tick(start-offset,-crossSize);
                            if(s.TicksPosition==Slider.TickPosition.Center)Tick((across-crossSize)/2+offset,crossSize);
                            void Tick(int crossAt,int wide)
                            {
                                var r=Along(at,crossAt,axis,wide);
                                Rect(r.Position.X,r.Position.Y,r.Size.X,r.Size.Y,Colors.White,viewTexture:tick);
                            }
                        }
                    }
                    int grabAt=(int)(vertical?along-sliderRatio*area-grabAxis+shift:sliderRatio*area-shift);
                    int grabAcross=across/2-grabCross/2+s.GetThemeConstant("grabber_offset");
                    var box=Along(grabAt,grabAcross,grabAxis,grabCross);
                    Rect(box.Position.X,box.Position.Y,box.Size.X,box.Size.Y,Colors.White,viewTexture:grabber);
                    break;
                }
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
            }
            case ProgressBar progress:
                var fill=new Color(.30f,.59f,.80f);
                if(progress.FindStyleBox("background") is {} background)PaintBox(background,new(Vector2.Zero,size));
                else Rect(0,0,size.X,size.Y,Grey(.21f));
                if(progress.Indeterminate)
                {
                    var moving=progress.IndeterminateFill();
                    if(moving.HasArea())
                    {
                        if(progress.FindStyleBox("fill") is {} barStyle)PaintBox(barStyle,moving);
                        else Rect(moving.Position.X,moving.Position.Y,moving.Size.X,moving.Size.Y,fill);
                    }
                    break;
                }
                if(progress.FindStyleBox("fill") is {} determinate)
                {
                    PaintBox(determinate,progress.DeterminateFill(determinate.GetMinimumSize()));
                    break;
                }
                var ratio=(float)progress.Ratio;
                if(progress.FillMode==1)Rect(size.X*(1-ratio),0,size.X*ratio,size.Y,fill);
                else if(progress.FillMode==2)Rect(0,0,size.X,size.Y*ratio,fill);
                else if(progress.FillMode==3)Rect(0,size.Y*(1-ratio),size.X,size.Y*ratio,fill);
                else Rect(0,0,size.X*ratio,size.Y,fill);
                break;
        }
#if NETDOT2D_TEXT
        if(_text is {} text)
        {
            if(control is Label styled&&TextHost.HasStyledLabelFont(styled))
            {
                text.DrawStyled(styled,surface,(bounds,tint,handle)=>Rect(bounds.Position.X,bounds.Position.Y,bounds.Size.X,bounds.Size.Y,tint,handle));
            }
            else if(control is Button {HasThemeCaption:true} button&&button.Text.Length>0&&button.FindThemeFont() is {} font)
            {
                string state=ButtonState(button);
                var content=button.ButtonContentArea(new(6,6));
                var offset=content.Position;
                var available=content.Size;
                var reserve=button.CaptionIndicatorReserve+button.CaptionIconInsets(available);
                offset.X+=reserve.X;available.X-=reserve.X+reserve.Y;
                int px=button.GetThemeFontSize("font_size");
                var flags=button.AutowrapMode switch
                {
                    TextServer.AutowrapMode.Arbitrary=>TextServer.LineBreakFlag.GraphemeBound,
                    TextServer.AutowrapMode.Word=>TextServer.LineBreakFlag.WordBound,
                    _=>TextServer.LineBreakFlag.WordBound|TextServer.LineBreakFlag.Adaptive
                };
                var captions=button.AutowrapMode==TextServer.AutowrapMode.Off?
                    [button.Text.Replace('\n',' ').Replace('\r',' ')]:
                    TextParagraph.Wrap(button.Text,font,px,Math.Max(1,available.X),flags);
                float lineHeight=font.GetHeight(px);
                float baseline=offset.Y+MathF.Max(0,(available.Y-lineHeight*captions.Count)/2)+font.GetAscent(px);
                var tint=button.FindThemeColor(state=="normal"?"font_color":"font_"+state+"_color")??button.GetThemeColor("font_color");
                if(available.X>0)
                    foreach(string line in captions)
                    {
                        var caption=CaptionFit.Trim(font,line,px,available.X,button.TextOverrunBehavior);
                        var (handle,bounds)=text.GetRun(new(font,new(offset.X,baseline),caption,button.Alignment,available.X,px,0),surface);
                        if(handle!=0)Rect(bounds.Position.X,bounds.Position.Y,bounds.Size.X,bounds.Size.Y,tint,handle);
                        baseline+=lineHeight;
                    }
            }
            else
            {
                var (handle,tint)=text.Get(control);
                if(handle!=0&&tint is {} c)Rect(0,0,MathF.Ceiling(size.X),MathF.Ceiling(size.Y),new(c[0],c[1],c[2],c[3]),handle);
            }
        }
#endif
    }
}
