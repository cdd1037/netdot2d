using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    // Four tint values, four scalar uniforms and six vec4 uniforms precede draw flags.
    private const int PaintFlags=32, PaintLength=PaintFlags+1;
    private const int VectorUniforms=1, ExtraSamplers=2, CanvasBuiltins=4;

    private int _canvasFormat;
    private readonly bool _forceOffscreenCanvas=Environment.GetEnvironmentVariable("NETDOT2D_FORCE_OFFSCREEN_CANVAS")=="1";
    private sealed class OffscreenCanvasRequired:Exception;
    private bool ReadsCanvas(Node node)=>InCurrentSurface(node)&&node is CanvasItem item&&item.IsVisibleInTree()&&
        (item is BackBufferCopy {CopyMode:not BackBufferCopy.CopyModeEnum.Disabled}||
         item.ResolveMaterial() is ShaderMaterial {Shader.ScreenSampler:>=0});
    private bool HasScreenReader(CanvasItem[] order)
    {
        foreach(var item in order)if(ReadsCanvas(item))return true;
        return false;
    }
    private void RequireOffscreen()
    {
        if(_canvasFormat!=0)throw new OffscreenCanvasRequired();
    }

    private nint CanvasPipeline(CanvasItem item,float* paint,bool tiles=false)
    {
        var material=item.ResolveMaterial();
        var shader=material as ShaderMaterial;
        for(int i=0;i<4;i++)paint[4+i]=shader is null?0:shader.Values[i];
        paint[PaintFlags]=0;
        if(shader?.Shader is {} shaderAsset)
        {
            if(tiles)throw new NotSupportedException("external shaders on instanced TileMapLayer");
            if(!shader.VectorValues.IsEmpty)
            {
                shader.VectorValues.CopyTo(new Span<float>(paint+8,24));
                paint[PaintFlags]=VectorUniforms;
            }
            if(!shader.SamplerTextures.IsEmpty)paint[PaintFlags]+=ExtraSamplers;
            if(shaderAsset.CanvasBuiltins)paint[PaintFlags]+=CanvasBuiltins;
            return _assets.Pipeline(shaderAsset.ProgramId,format:_canvasFormat);
        }
        return _assets.Pipeline(tiles?"tiles":"default",Blend(material),_canvasFormat);
    }
    private static int? Blend(Material? material)=>(material as CanvasItemMaterial)?.BlendMode switch
        {
            null or CanvasItemMaterial.BlendModeEnum.Mix=>null,
            CanvasItemMaterial.BlendModeEnum.Add=>1,
            CanvasItemMaterial.BlendModeEnum.Sub=>3,
            CanvasItemMaterial.BlendModeEnum.Mul=>4,
            CanvasItemMaterial.BlendModeEnum.PremultAlpha=>5,
            _=>throw new NotSupportedException("unsupported canvas blend mode")
        };
    private static void SetTint(float* paint,Color color)
    {
        paint[0]=color.R;paint[1]=color.G;paint[2]=color.B;paint[3]=color.A;
    }
    private static void WriteAffine(Transform2D transform,float* affine)
    {
        affine[0]=transform.X.X;affine[1]=transform.X.Y;affine[2]=transform.Y.X;affine[3]=transform.Y.Y;
        affine[4]=transform.Origin.X;affine[5]=transform.Origin.Y;
    }
    private void PaintDrawList(CanvasItem item,Transform2D transform,float* rect,float* paint,float* affine,
        UiRect? itemClip,ref UiRect? activeClip,Transform2D? logicalTransform=null)
    {
        var commands=item.DrawList();
        var solids=GetSolidBatch(item,commands);
        if(commands.Count==0)return;
        nint program=0;
        var modulation=item.ResolveModulation();
        var previous=transform;
        WriteAffine(transform,affine);
        int solidOffset=0,clipIndex=0;
        bool restoreClip=false;
        var clips=item.DrawClips;
        float* roundedOrigins=stackalloc float[2*64];
        for(int i=0;i<commands.Count;i++)
        {
            if(clips is not null&&clipIndex<clips.Count&&clips[clipIndex].Start==i)
            {
                var clip=clips[clipIndex++];
                var logical=CanvasClipBounds(logicalTransform??item.GetGlobalTransformWithCanvas(),clip.Bounds);
                if(!clip.Bounds.HasArea()||!SetClip(itemClip?.Intersect(logical)??logical,ref activeClip))
                {
                    if(restoreClip){SetClip(itemClip,ref activeClip);restoreClip=false;}
                    for(;i<clip.End;i++)solidOffset+=commands[i].Geometry?.Length??0;
                    i--;continue;
                }
                restoreClip=true;
            }
            else if(restoreClip&&clips is not null&&i==clips[clipIndex-1].End)
            {
                SetClip(itemClip,ref activeClip);restoreClip=false;
            }
            var cmd=commands[i];
            var current=cmd.LocalTransform is {} local?transform*local:transform;
            if(current!=previous){WriteAffine(current,affine);previous=current;}
            SetTint(paint,cmd.Color*modulation);
            if(cmd.Patch is {} patch)
            {
                if(!PaintNinePatch(item,patch,cmd.Color*modulation,current))
                    foreach(var slice in cmd.PatchSlices!.Value)
                    {
                        rect[0]=slice.Target.Position.X;rect[1]=slice.Target.Position.Y;
                        rect[2]=slice.Target.Size.X;rect[3]=slice.Target.Size.Y;
                        SubmitTexture(ref program,item,patch.Texture,slice.Source,false,rect,paint,affine);
                    }
                continue;
            }
            if(cmd.Geometry is {} geometry)
            {
                var material=item.ResolveMaterial();
                if(material is ShaderMaterial {Shader:not null})
                {
                    if(!cmd.ThinStroke)throw new NotSupportedException("external shader on solid mesh");
                    // Custom quad shaders retain the existing one-unit strip path.
                    for(int j=1;j<geometry.Length;j++)
                    {
                        var origin=geometry[j-1].Point;var delta=geometry[j].Point-origin;
                        float length=delta.Length();
                        if(length<=0)continue;
                        var direction=delta/length;
                        WriteAffine(current*new Transform2D(direction,new(-direction.Y,direction.X),origin),affine);
                        Draw(0,-.5f,length,1);
                    }
                    WriteAffine(current,affine);
                }
                else
                {
                    FlushCanvasQuads();
                    var handle=_assets.Pipeline("solid",Blend(material),_canvasFormat,lineStrip:cmd.ThinStroke);
                    Gpu.s2_draw_solid(_gpu,handle,solids,solidOffset,geometry.Length,affine,paint);
                }
                solidOffset+=geometry.Length;
                continue;
            }
            var (p,s)=cmd.Rect;
            if(cmd.RoundedStyle is {} style)
            {
                if(CanDrawRounded(item,style))
                {
                    // The same box is often painted at many positions, including on tile ranges.
                    // Never cross a clip/state boundary or reorder different draws.
                    int clipStart=clips is not null&&clipIndex<clips.Count?clips[clipIndex].Start:commands.Count;
                    int clipEnd=restoreClip&&clips is not null?clips[clipIndex-1].End:commands.Count;
                    int end=Math.Min(Math.Min(clipStart,clipEnd),i+64);
                    int count=0;
                    for(int j=i;j<end;j++)
                    {
                        var next=commands[j];
                        if(!ReferenceEquals(next.RoundedStyle,style)||next.Rect.Size!=s||next.LocalTransform!=cmd.LocalTransform)break;
                        var origin=current*(next.Rect.Position+style.ExpandedOffset);
                        roundedOrigins[2*count]=origin.X;roundedOrigins[2*count+1]=origin.Y;
                        count++;
                    }
                    if(count>0){DrawRounded(item,style,s,current,roundedOrigins,count,affine);i+=count-1;continue;}
                }
                var at=p+style.ExpandedOffset;
                foreach(var piece in style.GetPieces(s))
                {
                    if(!piece.Border&&!style.DrawCenter)continue;
                    var tint=(piece.Border?style.BorderColor:style.BgColor)*modulation;
                    if(tint.A<=0)continue;
                    SetTint(paint,tint with {A=tint.A*piece.Coverage});
                    Draw(at.X+piece.Rect.Position.X,at.Y+piece.Rect.Position.Y,piece.Rect.Size.X,piece.Rect.Size.Y);
                }
                continue;
            }
            if(cmd.Text is {} text)
            {
#if NETDOT2D_TEXT
                var host=_text??throw new InvalidDataException("Canvas text requires a packed font");
                var (handle,box)=host.GetRun(text,item.OversampleWithScale?current:_surface.Transform);
                if(handle!=0)Draw(box.Position.X,box.Position.Y,box.Size.X,box.Size.Y,handle);
                continue;
#else
                throw new InvalidDataException("Canvas text requires the text build");
#endif
            }
            if(cmd.Texture is {} texture)
            {
                rect[0]=p.X;rect[1]=p.Y;rect[2]=s.X;rect[3]=s.Y;
                if(cmd.TextureMask is {} mask)
                    DrawMaskedQuad(item,texture,mask,rect,cmd.Color*modulation,affine);
                else SubmitTexture(ref program,item,texture,cmd.Source,cmd.FilterClip,rect,paint,affine,cmd.Tile,cmd.RepeatOverride);
            }
            else if(cmd.Filled)Draw(p.X,p.Y,s.X,s.Y);
            else
            {
                float w=MathF.Min(cmd.Width,MathF.Min(s.X,s.Y)/2);
                Draw(p.X,p.Y,s.X,w);Draw(p.X,p.Y+s.Y-w,s.X,w);
                Draw(p.X,p.Y+w,w,s.Y-2*w);Draw(p.X+s.X-w,p.Y+w,w,s.Y-2*w);
            }
        }
        if(restoreClip)SetClip(itemClip,ref activeClip);
        void Draw(float x,float y,float w,float h,nint texture=0)
        {
            if(w<=0||h<=0)return;
            rect[0]=x;rect[1]=y;rect[2]=w;rect[3]=h;
            if(program==0)program=CanvasPipeline(item,paint);
            DrawAffine(program,item,texture==0?_white:texture,rect,paint,affine);
        }
    }
    private static UiRect CanvasClipBounds(Transform2D transform,Rect2 bounds)
    {
        var a=transform*bounds.Position;var b=transform*bounds.End;
        var c=transform*new Vector2(bounds.Position.X,bounds.End.Y);
        var d=transform*new Vector2(bounds.End.X,bounds.Position.Y);
        float left=MathF.Min(MathF.Min(a.X,b.X),MathF.Min(c.X,d.X));
        float top=MathF.Min(MathF.Min(a.Y,b.Y),MathF.Min(c.Y,d.Y));
        float right=MathF.Max(MathF.Max(a.X,b.X),MathF.Max(c.X,d.X));
        float bottom=MathF.Max(MathF.Max(a.Y,b.Y),MathF.Max(c.Y,d.Y));
        return new(left,top,right-left,bottom-top);
    }

    private readonly bool _forceSplitNinePatch=Environment.GetEnvironmentVariable("NETDOT2D_FORCE_SPLIT_NINE_PATCH")=="1";
    private bool PaintNinePatch(CanvasItem item,StyleBoxTexture.NinePatch patch,Color tint,Transform2D transform)
    {
        var material=item.ResolveMaterial();
        bool linear=item.UsesLinearTextureFilter();
        if(_forceSplitNinePatch||!_assets.HasNinePatch||material is ShaderMaterial||
            patch.Texture is ViewportTexture||item.ResolveTextureRepeat()!=CanvasItem.TextureRepeatEnum.Disabled)
            return false;
        float patternX=patch.Source.Size.X-patch.Insets.X-patch.Insets.Z;
        float patternY=patch.Source.Size.Y-patch.Insets.Y-patch.Insets.W;
        if(!linear)
        {
            // Nearest filtering is discontinuous on texel boundaries; the one-quad rasterizer
            // interpolates slightly differently there. Keep the old path when a tie is possible.
            bool aligned=transform.X==new Vector2(1,0)&&transform.Y==new Vector2(0,1)&&
                IsInteger(patch.Target.Position.X+transform.Origin.X)&&IsInteger(patch.Target.Position.Y+transform.Origin.Y);
            if(!SafeNearest(patch.Horizontal,patch.Target.Size.X,patch.Source.Position.X,patternX,patch.Insets.X,patch.Insets.Z,aligned)||
               !SafeNearest(patch.Vertical,patch.Target.Size.Y,patch.Source.Position.Y,patternY,patch.Insets.Y,patch.Insets.W,aligned))
                return false;
        }
        if((patch.Horizontal!=StyleBoxTexture.AxisStretchMode.Stretch||patch.Vertical!=StyleBoxTexture.AxisStretchMode.Stretch)&&
            _assets.ProgramDescriptor("nine_patch").VectorNames?.Contains("patch_modes")!=true)return false;
        var program=_assets.Pipeline("nine_patch",Blend(material),_canvasFormat);
        var rect=stackalloc float[]{patch.Target.Position.X,patch.Target.Position.Y,patch.Target.Size.X,patch.Target.Size.Y};
        var paint=stackalloc float[PaintLength];
        new Span<float>(paint,PaintLength).Clear();
        SetTint(paint,tint);
        paint[8]=patch.Source.Position.X;paint[9]=patch.Source.Position.Y;
        paint[10]=patch.Source.Size.X;paint[11]=patch.Source.Size.Y;
        paint[12]=patch.Target.Size.X;paint[13]=patch.Target.Size.Y;paint[14]=patch.DrawCenter?1:0;
        paint[16]=patch.Insets.X;paint[17]=patch.Insets.Y;paint[18]=patch.Insets.Z;paint[19]=patch.Insets.W;
        var affine=stackalloc float[6];
        WriteAffine(transform,affine);
        paint[20]=(int)patch.Horizontal;paint[21]=(int)patch.Vertical;
        FlushCanvasQuads();
        Gpu.s2_draw_vectors(_gpu,program,_assets.Get(patch.Texture),rect,paint,affine,null,null,linear?1:0);
        return true;
    }

    private static bool IsInteger(float x)=>float.IsFinite(x)&&x==MathF.Truncate(x);
    private static bool SafeNearest(StyleBoxTexture.AxisStretchMode mode,float extent,float offset,float pattern,
        float start,float end,bool aligned)
    {
        if(mode==StyleBoxTexture.AxisStretchMode.Stretch)return pattern==1;
        if(!aligned||!IsInteger(extent)||!IsInteger(offset)||!IsInteger(pattern)||!IsInteger(start)||!IsInteger(end)||
            extent>16384||pattern>16384)return false;
        int center=(int)(extent-start-end);
        if(center<=0||mode==StyleBoxTexture.AxisStretchMode.Tile)return true;
        int cycles=Math.Max(1,(int)MathF.Floor(center/pattern+.5f));
        // At a pixel center, (2*x+1) * cycles * pattern / (2*center) must not be integral.
        int a=cycles*(int)pattern,b=2*center;
        while(b!=0)(a,b)=(b,a%b);
        return (2*center/a)%2==0;
    }

    private void DrawMaskedQuad(CanvasItem item,Texture2D texture,Vector2[] fan,float* rect,Color color,float* affine)
    {
        var material=item.ResolveMaterial();
        if(material is ShaderMaterial)throw new NotSupportedException("external shader on a radial TextureProgressBar");
        var paint=stackalloc float[PaintLength];
        SetTint(paint,color);
        paint[4]=fan.Length;paint[5]=paint[6]=paint[7]=0;
        new Span<float>(paint+8,24).Clear();
        for(int i=0;i<fan.Length;i++){paint[8+2*i]=fan[i].X;paint[9+2*i]=fan[i].Y;}
        // Keep the untrimmed destination for local UVs even if an AtlasTexture
        // margin causes SubmitTexture to clip and relocate the actual quad.
        new ReadOnlySpan<float>(rect,4).CopyTo(new Span<float>(paint+24,4));
        paint[PaintFlags]=VectorUniforms;
        nint program=0;
        SubmitTexture(ref program,item,texture,null,false,rect,paint,affine,builtin:"radial");
    }

    private void DrawAffine(nint program,CanvasItem item,nint texture,float* rect,float* paint,float* affine)=>
        DrawShaderQuad(program,item,texture,rect,paint,affine,null,null,false);

    private void DrawShaderQuad(nint program,CanvasItem item,nint primary,float* rect,float* paint,float* affine,float* uv,float* clip,bool linear,bool tile=false,int textureWidth=0,int textureHeight=0,CanvasItem.TextureRepeatEnum repeatOverride=default)
    {
        int flags=(int)paint[PaintFlags];
        var repeat=tile?CanvasItem.TextureRepeatEnum.Enabled:repeatOverride!=default?repeatOverride:item.ResolveTextureRepeat();
        if(flags==0&&QueueCanvasQuad(program,primary,rect,paint,affine,uv,clip,linear,repeat,textureWidth,textureHeight))return;
        FlushCanvasQuads(); // Custom programs and screen snapshots form an ordering barrier.
        if((flags&(ExtraSamplers|CanvasBuiltins))!=0)
        {
            var material=(ShaderMaterial)item.ResolveMaterial()!;
            var textures=material.SamplerTextures;
            var filters=material.Shader!.SamplerLinear;
            var handles=stackalloc nint[4];
            uint bits=0; // Low bits: linear filtering. Bits 8–11: mip filtering for this sampler.
            for(int i=0;i<textures.Length;i++)
            {
                if(i==material.Shader.ScreenSampler)
                {
                    RequireOffscreen();
                    int mipFilter=material.Shader.ScreenMipmaps?(filters[i]?2:1):0;
                    handles[i]=Gpu.s2_screen_texture(_gpu,mipFilter);
                    if(mipFilter!=0)bits|=1u<<(8+i);
                    if(handles[i]==0)throw Gpu.Fail("copy canvas for screen shader");
                }
                else if(textures[i] is ViewportTexture)
                    throw new NotSupportedException("ViewportTexture is not supported as an extra shader sampler");
                else handles[i]=textures[i] is {} texture?_assets.Get(texture):_white;
                if(filters[i])bits|=1u<<i;
            }
            if((flags&CanvasBuiltins)!=0||repeat is CanvasItem.TextureRepeatEnum.Enabled or CanvasItem.TextureRepeatEnum.Mirror)
            {
                if(Gpu.s2_draw_canvas_v2(_gpu,program,primary,rect,paint,affine,uv,clip,linear?1:0,
                    (flags&VectorUniforms)!=0?1:0,handles,textures.Length,bits,(int)repeat)==0)
                    throw Gpu.Fail("draw external canvas shader");
            }
            else Gpu.s2_draw_samplers(_gpu,program,primary,rect,paint,affine,uv,clip,linear?1:0,
                (flags&VectorUniforms)!=0?1:0,handles,textures.Length,bits);
        }
        else if(repeat is CanvasItem.TextureRepeatEnum.Enabled or CanvasItem.TextureRepeatEnum.Mirror)
        {
            if(Gpu.s2_draw_canvas_v2(_gpu,program,primary,rect,paint,affine,uv,clip,linear?1:0,
                (flags&VectorUniforms)!=0?1:0,null,0,0,(int)repeat)==0)
                throw Gpu.Fail("draw repeating canvas texture");
        }
        else if((flags&VectorUniforms)!=0)Gpu.s2_draw_vectors(_gpu,program,primary,rect,paint,affine,uv,clip,linear?1:0);
        else Gpu.s2_draw_region(_gpu,program,primary,rect,paint,affine,uv,clip,linear?1:0);
    }
    private void SubmitTexture(ref nint program,CanvasItem item,Texture2D texture,Rect2? source,bool filterClip,float* rect,float* paint,float* affine,
        bool tile=false,CanvasItem.TextureRepeatEnum repeatOverride=default,string? builtin=null)
    {
        bool linear=item.UsesLinearTextureFilter();
        if(texture is ViewportTexture viewport)
        {
            if(_activeViewport is not null)
                throw new NotSupportedException("Sampling a ViewportTexture from inside a SubViewport is not supported");
            if(viewport.Source is not {} view)return;
            view.TextureObserved=true;
            if(CurrentViewportTarget(view) is not {} target)return;
            var tint=new Color(paint[0],paint[1],paint[2],paint[3]);
            nint viewportProgram;
            if(target.Premultiplied)
            {
                if(item.ResolveMaterial() is not null)
                    throw new NotSupportedException("A transparent ViewportTexture requires the default canvas material");
                viewportProgram=_assets.Pipeline("default",5,_canvasFormat);
                paint[PaintFlags]=0;
                SetTint(paint,new(tint.R*tint.A,tint.G*tint.A,tint.B*tint.A,tint.A));
            }
            else
            {
                if(program==0)program=TexturePipeline(item,paint,builtin);
                viewportProgram=program;
            }
            if(source is null&&!linear)DrawAffine(viewportProgram,item,target.Texture,rect,paint,affine);
            else
            {
                var viewportRegion=source??new Rect2(0,0,viewport.GetWidth(),viewport.GetHeight());
                var coords=stackalloc float[]{viewportRegion.Position.X/viewport.GetWidth(),viewportRegion.Position.Y/viewport.GetHeight(),
                    viewportRegion.Size.X/viewport.GetWidth(),viewportRegion.Size.Y/viewport.GetHeight()};
                var bounds=stackalloc float[]{1,1,-1,-1};
                DrawShaderQuad(viewportProgram,item,target.Texture,rect,paint,affine,coords,bounds,linear);
            }
            SetTint(paint,tint);
            return;
        }
        if(texture is not AtlasTexture&&source is null&&!linear)
        {
            if(program==0)program=TexturePipeline(item,paint,builtin);
            DrawShaderQuad(program,item,_assets.Get(texture),rect,paint,affine,null,null,false,tile,
                texture.GetWidth(),texture.GetHeight(),repeatOverride);return;
        }
        if(texture is AtlasTexture)
        {
            float x=rect[0],y=rect[1],signX=rect[2]<0?-1:1,signY=rect[3]<0?-1:1;
            var output=new Rect2(x,y,MathF.Abs(rect[2]),MathF.Abs(rect[3]));
            if(!TextureRegions.Resolve(texture,output,source,filterClip,out var sheet,out var mapped,out source,out filterClip))return;
            rect[0]=x+(mapped.Position.X-x)*signX;rect[1]=y+(mapped.Position.Y-y)*signY;
            rect[2]=mapped.Size.X*signX;rect[3]=mapped.Size.Y*signY;
            texture=sheet;
        }
        var w=texture.GetWidth();var h=texture.GetHeight();
        var region=source??new Rect2(0,0,w,h);
        var uv=stackalloc float[]{region.Position.X/w,region.Position.Y/h,region.Size.X/w,region.Size.Y/h};
        var clip=stackalloc float[]{1,1,-1,-1};
        if(filterClip)
        {
            float x=MathF.Min(.5f,region.Size.X/2),y=MathF.Min(.5f,region.Size.Y/2);
            clip[0]=(region.Position.X+x)/w;clip[1]=(region.Position.Y+y)/h;
            clip[2]=(region.End.X-x)/w;clip[3]=(region.End.Y-y)/h;
        }
        if(program==0)program=TexturePipeline(item,paint,builtin);
        var handle=_assets.Get(texture);
        DrawShaderQuad(program,item,handle,rect,paint,affine,uv,clip,linear,tile,w,h,repeatOverride);
    }

    private nint TexturePipeline(CanvasItem item,float* paint,string? builtin)=>
        builtin is null?CanvasPipeline(item,paint):_assets.Pipeline(builtin,Blend(item.ResolveMaterial()),_canvasFormat);

    private void CopyBackBuffer(BackBufferCopy copy,Transform2D surface)
    {
        if(copy.CopyMode==BackBufferCopy.CopyModeEnum.Disabled)return;
        RequireOffscreen();
        FlushCanvasQuads();
        if(copy.CopyMode==BackBufferCopy.CopyModeEnum.Viewport)
        {
            if(Gpu.s2_copy_screen(_gpu,0,0,0,0,1)==0)throw Gpu.Fail("copy viewport");
            return;
        }
        var rectangle=copy.Rect;
        if(!rectangle.HasArea())return;
        var canvas=surface*copy.GetGlobalTransformWithCanvas();
        var a=canvas*rectangle.Position;var b=canvas*rectangle.End;
        var c=canvas*new Vector2(rectangle.End.X,rectangle.Position.Y);
        var d=canvas*new Vector2(rectangle.Position.X,rectangle.End.Y);
        float left=MathF.Min(MathF.Min(a.X,b.X),MathF.Min(c.X,d.X));
        float top=MathF.Min(MathF.Min(a.Y,b.Y),MathF.Min(c.Y,d.Y));
        float right=MathF.Max(MathF.Max(a.X,b.X),MathF.Max(c.X,d.X));
        float bottom=MathF.Max(MathF.Max(a.Y,b.Y),MathF.Max(c.Y,d.Y));
        if(!float.IsFinite(left)||!float.IsFinite(top)||!float.IsFinite(right)||!float.IsFinite(bottom))return;
        int x=(int)Math.Clamp(MathF.Floor(left),_surface.X,_surface.X+_surface.Width);
        int y=(int)Math.Clamp(MathF.Floor(top),_surface.Y,_surface.Y+_surface.Height);
        int w=(int)Math.Clamp(MathF.Ceiling(right),_surface.X,_surface.X+_surface.Width)-x;
        int h=(int)Math.Clamp(MathF.Ceiling(bottom),_surface.Y,_surface.Y+_surface.Height)-y;
        if(w>0&&h>0&&Gpu.s2_copy_screen(_gpu,x,y,w,h,0)==0)throw Gpu.Fail("copy viewport region");
    }

    private bool _drawingSurface;
    private void Paint(byte* capture)
    {
#if NETDOT2D_TEXT
        _text?.Prepare();
#endif
        var order=_paintOrder.GetValueOrDefault(_activeViewport?.Node??InputViewport)?.Resolve()??[];
        bool root=_gpu==_rootGpu;
        bool retain=root&&(_rootReadbackRequested||_tree?.HasPostDrawWaiters==true||RenderingServer.HasPostDrawListeners);
        if(root)_rootReadbackReady=false;
        bool direct=capture==null&&root&&!retain&&!_forceOffscreenCanvas&&
            _tree?.Root.TransparentBg!=true&&!HasScreenReader(order);
        if(Gpu.s2_begin_v2(_gpu,direct?1:0)==0)throw Gpu.Fail("begin");
        _canvasFormat=Gpu.s2_canvas_format(_gpu);
        _drawingSurface=true;
        try
        {
            try{PaintCanvas(order);}
            catch(OffscreenCanvasRequired) when(_canvasFormat!=0)
            {
                // A draw callback may introduce a screen reader after preflight.
                // Reuse the already acquired swapchain image for the final blit.
                _quadCount=0;
                if(Gpu.s2_resume_offscreen(_gpu)==0)throw Gpu.Fail("restart canvas offscreen");
                _canvasFormat=0;
                PaintCanvas(order);
            }
            FlushCanvasQuads();
            PaintIntegerLetterbox();
            var drawsToTarget=_canvasFormat==0;
            if(Gpu.s2_end(_gpu,capture)==0)throw Gpu.Fail("end");
            if(root)
            {
                _rootReadbackReady=drawsToTarget;
                if(drawsToTarget)_rootReadbackRequested=false;
            }
        }
        catch
        {
            _quadCount=0;
            Gpu.s2_abort_frame(_gpu);
            throw;
        }
        finally
        {
            _canvasFormat=0;
            _drawingSurface=false;
            _parallaxFrames.Clear();
            if(_gpu==_rootGpu&&(_surface!=_rootSurface||_windowPixels!=_rootPixels))
                UseSurface(_rootGpu,_rootSurface,_rootPixels,null,null);
        }
    }

    private void PaintCanvas(CanvasItem[] order)
    {
        _parallaxFrames.Clear();
        UiRect? activeClip=null;
        SetClip(null,ref activeClip);
        float* rect=stackalloc float[4];
        float* paint=stackalloc float[PaintLength];
        float* affine=stackalloc float[6];
        var surface=_surface.Transform;
        for(int i=0;i<order.Length;i++)
        {
            if(order[i] is Control {ClipChildren:not CanvasItem.ClipChildrenMode.Disabled} owner
                &&TryPaintClipGroup(order,owner,ref i,rect,paint,affine,ref activeClip))continue;
            PaintCanvasItem(order[i],surface,rect,paint,affine,ref activeClip);
        }
    }

    private void PaintCanvasItem(Node n,Transform2D surface,float* rect,float* paint,float* affine,ref UiRect? activeClip)
    {
        if(!InCurrentSurface(n)||n is not CanvasItem item)return;
        item.FlushCanvasTransformNotification();
        if(!item.IsVisibleInTree())return;
        if(n is Control control)
        {
            var clipping=control.AncestorClip(_clipGroupOwner);
            if(control.ClipsBuiltInDrawing)clipping=clipping?.Intersect(control.CanvasBounds(control.Size))??control.CanvasBounds(control.Size);
            if(control.ClipChildren!=CanvasItem.ClipChildrenMode.Only&&SetClip(clipping,ref activeClip))
            {
                var controlTransform=surface*control.GetGlobalTransformWithCanvas();
                PaintControl(control,controlTransform,rect,paint,affine);
                PaintDrawList(control,controlTransform,rect,paint,affine,clipping,ref activeClip);
            }
            return;
        }
        if(n is BackBufferCopy copy){CopyBackBuffer(copy,surface);return;}
        var clip=item.AncestorClip(_clipGroupOwner);
        if(!SetClip(clip,ref activeClip))return;
        if(n is not Node2D canvas)return;
        if(_parallaxLayers?.TryGetValue(canvas,out var layer)==true)
        {
            PaintParallaxItem(canvas,layer,surface,rect,paint,affine,clip,ref activeClip);
            return;
        }
        PaintNode2D(canvas,surface*canvas.GetGlobalTransformWithCanvas(),rect,paint,affine,clip,ref activeClip);
    }

    private void PaintNode2D(Node2D item,Transform2D transform,float* rect,float* paint,float* affine,
        UiRect? clip,ref UiRect? activeClip,Transform2D? logicalTransform=null)
    {
        PaintDrawList(item,transform,rect,paint,affine,clip,ref activeClip,logicalTransform);
        Texture2D drawTexture;
        Rect2? sourceRegion=null;
        if(item is TileMapLayer {Enabled:true,Visible:true} map&&_tiles.TryGetValue(map,out var mesh))
        {
            // SetClip has already snapped this rect to pixels in the current target,
            // including the origin shift of a rounded clip group.
            var bounds=activeClip??CanvasClipPixels(null);
            var visible=TileWindow.FromClip(mesh.Atlas.Size,transform,bounds);
            if(visible.IsEmpty)return;
            var original=mesh.Original??(mesh.Atlas.HasVisibleAuthoredTiles(visible,transform,bounds)
                ?_assets.AcquireOriginalTiles(mesh):TileMesh.Empty);
            UpdateTiles(map,mesh,original,visible);
            PaintTiles(map,mesh,original,visible,transform,bounds,paint);
            return;
        }
        if(item is Sprite2D {Visible:true,Texture:{} a} s)
        {
            sourceRegion=s.GetFrameRegion();
            var size=sourceRegion?.Size??a.GetSize();
            rect[0]=s.Offset.X-(s.Centered?size.X/2:0);rect[1]=s.Offset.Y-(s.Centered?size.Y/2:0);
            rect[2]=size.X;rect[3]=size.Y;drawTexture=a;
        }
        else if(item is AnimatedSprite2D {Visible:true,CurrentTexture:{} frame} animated)
        {
            rect[0]=animated.Offset.X-(animated.Centered?frame.GetWidth()/2f:0);
            rect[1]=animated.Offset.Y-(animated.Centered?frame.GetHeight()/2f:0);
            rect[2]=frame.GetWidth();rect[3]=frame.GetHeight();drawTexture=frame;
            if(animated.FlipH||animated.FlipV)
            {
                transform*=new Transform2D(new(animated.FlipH?-1:1,0),new(0,animated.FlipV?-1:1),
                    new(animated.FlipH?2*rect[0]+rect[2]:0,animated.FlipV?2*rect[1]+rect[3]:0));
            }
        }
        else return;
        if(IsSpriteOutside(item,drawTexture,transform,rect,activeClip))return;
        WriteAffine(transform,affine);
        nint pipeline=0;
        SetTint(paint,item.ResolveModulation());
        SubmitTexture(ref pipeline,item,drawTexture,sourceRegion,sourceRegion is not null,rect,paint,affine);
    }
}
