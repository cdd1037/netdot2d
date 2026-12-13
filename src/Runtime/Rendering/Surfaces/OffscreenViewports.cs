using Godot;

namespace NetDot2D.Runtime;

internal sealed partial class PlayerHost
{
    private sealed class OffscreenViewport(SubViewport node)
    {
        public SubViewport Node {get;}=node;
        public nint Handle;
        public Vector2I Size;
    }

    private bool _rootReadbackReady,_rootReadbackRequested;
    private unsafe Image? ReadViewportImage(Viewport view)
    {
        // Never read the render target from inside its own draw callback.
        if(_drawingSurface||view.Tree!=_tree)return null;
        nint handle,texture;
        int width,height;
        if(view==_tree?.Root)
        {
            if(!_rootReadbackReady){_rootReadbackRequested=true;return null;}
            handle=_rootGpu;texture=Gpu.s2_target(handle);width=_width;height=_height;
        }
        else if(view is SubViewport sub)
        {
            if(!_offscreenViewports.TryGetValue(sub,out var target)||target.Size!=sub.Size||sub.TargetHandle==0)
            {sub.TextureObserved=true;return null;}
            handle=target.Handle;texture=sub.TargetHandle;width=target.Size.X;height=target.Size.Y;
        }
        else return null;
        if(texture==0||width<1||height<1)return null;
        int length=checked(4*width*height);
        var rgba=new byte[length];
        fixed(byte* pixels=rgba)
            if(Gpu.s2_read_texture_rgba(handle,texture,width,height,pixels)==0)throw Gpu.Fail("read viewport texture");
        if(view is SubViewport {TargetPremultiplied:true})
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

    private void RetireDetachedViewport(Node node)
    {
        if(node is SubViewport view)_detachedViewports.Add(view);
    }

    private void PaintOffscreenViewports()
    {
        foreach(var stale in _detachedViewports)
            if(stale.GetTree()!=_tree&&_offscreenViewports.Remove(stale,out var target))RetireViewport(target);
        _detachedViewports.Clear();
        if(_viewportNodes.Length==0)return;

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
                _=>null
            };
            if(source is not null)visibleTextures.Add(source);
        }

        foreach(var viewport in _viewportNodes)
        {
            if(viewport.GetTree()!=_tree)continue;
            if(viewport.Parent?.GetViewport() is SubViewport)
                throw new NotSupportedException($"{viewport.Name}: nested SubViewport rendering");
            if(!viewport.IsDialogBranchVisible())continue;
            var mode=viewport.RenderTargetUpdateMode;
            bool observed=viewport.TextureObserved;
            viewport.TextureObserved=false;
            if(mode==SubViewport.UpdateMode.Disabled||
                mode==SubViewport.UpdateMode.WhenVisible&&!visibleTextures.Contains(viewport)&&!observed||
                mode==SubViewport.UpdateMode.WhenParentVisible&&viewport.Parent is CanvasItem parent&&!parent.IsVisibleInTree())
                continue;

            if(!_offscreenViewports.TryGetValue(viewport,out var target))
            {
                target=new(viewport);
                _offscreenViewports.Add(viewport,target);
            }
            var size=viewport.Size;
            if(target.Handle==0)
            {
                target.Handle=Gpu.s2_open_offscreen(_rootGpu,size.X,size.Y);
                if(target.Handle==0)throw Gpu.Fail("create SubViewport");
            }
            else if(size!=target.Size&&Gpu.s2_resize(target.Handle,size.X,size.Y)==0)throw Gpu.Fail("resize SubViewport");
            target.Size=size;
            Gpu.s2_target_transparent(target.Handle,viewport.TransparentBg?1:0);
            viewport.TargetHandle=Gpu.s2_target(target.Handle);
            DrawOffscreen(target);
            viewport.TargetPremultiplied=viewport.TransparentBg;
            if(mode==SubViewport.UpdateMode.Once)viewport.RenderTargetUpdateMode=SubViewport.UpdateMode.Disabled;
        }
    }

    private unsafe void DrawOffscreen(OffscreenViewport target)
    {
        CanvasSurface canvas=new(new(target.Size.X,target.Size.Y),0,0,target.Size.X,target.Size.Y);
        using var surface=new SurfaceScope(this,target.Handle,canvas,_windowPixels,_activeChild,target);
        Paint(null);
    }

    private static void RetireViewport(OffscreenViewport target)
    {
        target.Node.TargetHandle=0;
        if(target.Handle!=0)Gpu.s2_close(target.Handle);
    }

    private void DisposeOffscreenViewports()
    {
        foreach(var target in _offscreenViewports.Values)RetireViewport(target);
        _offscreenViewports.Clear();
        _detachedViewports.Clear();
        _visibleViewportTextures.Clear();
    }
}
