using Godot;

namespace NetDot2D.Runtime;

internal sealed partial class PlayerHost
{
    private sealed class OffscreenViewport(SubViewport node)
    {
        public SubViewport Node {get;}=node;
        public nint Handle,Texture;
        public bool Premultiplied;
        public Vector2I Size;
        public bool HasFrame=>Texture!=0&&Size==Node.Size;
    }

    private bool _rootReadbackReady,_rootReadbackRequested;
    private unsafe Image? ReadViewportImage(Viewport view)
    {
        // Never read the render target from inside its own draw callback.
        if(_drawingSurface||view.Tree!=_tree)return null;
        nint handle,texture;
        int width,height;
        bool premultiplied=false;
        if(view==_tree?.Root)
        {
            if(!_rootReadbackReady){_rootReadbackRequested=true;return null;}
            handle=_rootGpu;texture=Gpu.s2_target(handle);width=_width;height=_height;
        }
        else if(view is SubViewport sub)
        {
            // A readback-only consumer still observes the target on the next frame.
            sub.TextureObserved=true;
            if(CurrentViewportTarget(sub) is not {} target)return null;
            handle=target.Handle;texture=target.Texture;width=target.Size.X;height=target.Size.Y;
            premultiplied=target.Premultiplied;
        }
        else return null;
        if(texture==0||width<1||height<1)return null;
        int length=checked(4*width*height);
        var rgba=new byte[length];
        fixed(byte* pixels=rgba)
            if(Gpu.s2_read_texture_rgba(handle,texture,width,height,pixels)==0)throw Gpu.Fail("read viewport texture");
        if(premultiplied)
            for(int i=0;i<rgba.Length;i+=4)
            {
                int a=rgba[i+3];
                if(a is 0 or 255)continue;
                for(int c=0;c<3;c++)rgba[i+c]=(byte)Math.Min(255,(rgba[i+c]*255+a/2)/a);
            }
        return Image.CreateFromData(width,height,false,Image.Format.Rgba8,rgba);
    }

    private readonly Dictionary<SubViewport,OffscreenViewport> _offscreenViewports=[];
    private OffscreenViewport? _activeViewport;
    private SubViewport[] _viewportNodes=[];
    private CanvasItem[] _viewportTextureConsumers=[];
    private readonly List<SubViewport> _detachedViewports=[];
    private readonly HashSet<SubViewport> _visibleViewportTextures=[];

    private OffscreenViewport? CurrentViewportTarget(SubViewport viewport)=>
        viewport.Tree==_tree&&_offscreenViewports.TryGetValue(viewport,out var target)&&
        target.HasFrame?target:null;

    private void RetireDetachedViewport(Node node)
    {
        if(node is SubViewport view)_detachedViewports.Add(view);
    }

    private void RetireDetachedViewports()
    {
        foreach(var stale in _detachedViewports)
            if(stale.GetTree()!=_tree)RetireViewport(stale);
        _detachedViewports.Clear();
    }

    private void FindVisibleViewportTextures()
    {
        var visibleTextures=_visibleViewportTextures;
        visibleTextures.Clear();
        foreach(var node in _viewportTextureConsumers)
        {
            if(!node.Visible||!node.IsVisibleInTree()||node.GetViewport() is SubViewport)continue;
            if(node.NativeWindowOwner() is {Visible:false})continue;
            var source=node switch
            {
                SubViewportContainer container=>container.ChildViewport,
                TextureRect {Texture:ViewportTexture texture}=>texture.Source,
                Sprite2D {Texture:ViewportTexture texture}=>texture.Source,
                AnimatedSprite2D {CurrentTexture:ViewportTexture texture}=>texture.Source,
                _=>null
            };
            if(source is not null)visibleTextures.Add(source);
        }

    }

    private bool ShouldDrawViewport(SubViewport view,SubViewport.UpdateMode mode)
    {
        if(!view.IsDialogBranchVisible())return false;
        bool observed=view.TextureObserved;
        view.TextureObserved=false;
        // WhenParentVisible observes the enclosing render surface, not the
        // immediate scene parent. The visibility check above covers it.
        return mode switch
        {
            SubViewport.UpdateMode.Disabled=>false,
            SubViewport.UpdateMode.WhenVisible=>observed||_visibleViewportTextures.Contains(view),
            _=>true
        };
    }

    private void PaintOffscreenViewports()
    {
        RetireDetachedViewports();
        if(_viewportNodes.Length==0)return;
        FindVisibleViewportTextures();
        foreach(var viewport in _viewportNodes)
        {
            if(viewport.GetTree()!=_tree)continue;
            if(viewport.Parent?.GetViewport() is SubViewport)
                throw new NotSupportedException($"{viewport.Name}: nested SubViewport rendering");
            var mode=viewport.RenderTargetUpdateMode;
            if(!ShouldDrawViewport(viewport,mode))
            {
                // Keep a same-size frozen frame but discard obsolete storage.
                if(_offscreenViewports.TryGetValue(viewport,out var stale)&&stale.Size!=viewport.Size)
                    RetireViewport(viewport);
                continue;
            }

            if(!_offscreenViewports.TryGetValue(viewport,out var target))
            {
                target=new(viewport);
                _offscreenViewports.Add(viewport,target);
            }
            var size=viewport.Size;
            var updateRevision=viewport.UpdateModeRevision;
            if(target.Handle==0)
            {
                target.Handle=Gpu.s2_open_offscreen(_rootGpu,size.X,size.Y);
                if(target.Handle==0)throw Gpu.Fail("create SubViewport");
            }
            else if(size!=target.Size&&Gpu.s2_resize(target.Handle,size.X,size.Y)==0)throw Gpu.Fail("resize SubViewport");
            target.Size=size;
            bool transparent=viewport.TransparentBg;
            Gpu.s2_target_transparent(target.Handle,transparent?1:0);
            DrawOffscreen(target);
            // Publish a frame only after submit. A draw callback may have
            // changed the desired size or transparency in the meantime.
            target.Texture=Gpu.s2_target(target.Handle);
            target.Premultiplied=transparent;
            // A callback can invalidate this render or choose another mode. Only
            // consume Once if the frame still matches the outstanding request.
            if(mode==SubViewport.UpdateMode.Once&&viewport.UpdateModeRevision==updateRevision&&
                viewport.Tree==_tree&&target.HasFrame&&viewport.TransparentBg==transparent)
                viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled;
        }
    }

    private unsafe void DrawOffscreen(OffscreenViewport target)
    {
        CanvasSurface canvas=new(new(target.Size.X,target.Size.Y),0,0,target.Size.X,target.Size.Y);
        using var surface=new SurfaceScope(this,target.Handle,canvas,_windowPixels,_activeChild,target);
        Paint(null);
    }

    private void RetireViewport(SubViewport node)
    {
        if(_offscreenViewports.Remove(node,out var target))CloseViewportTarget(target);
    }
    private static void CloseViewportTarget(OffscreenViewport target)
    {
        if(target.Handle!=0)Gpu.s2_close(target.Handle);
    }

    private void DisposeOffscreenViewports()
    {
        foreach(var target in _offscreenViewports.Values)CloseViewportTarget(target);
        _offscreenViewports.Clear();
        _detachedViewports.Clear();
        _visibleViewportTextures.Clear();
    }
}
