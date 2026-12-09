using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private UiRect? _clipGroupPixels;
    private Control? _clipGroupOwner;

    // A rounded panel can isolate a contiguous draw group without reading or replacing
    // the main canvas. Unsupported ordering/materials keep the existing rectangular clip.
    private bool TryPaintClipGroup(Control owner,ref int index,float* rect,float* paint,float* affine,ref UiRect? activeClip)
    {
        if(!_assets.HasRoundedMask||!InCurrentSurface(owner)||!owner.IsVisibleInTree()||!owner.IsDialogBranchVisible()||
            owner.ResolveMaterial() is not (null or CanvasItemMaterial {BlendMode:CanvasItemMaterial.BlendModeEnum.Mix}))
            return false;

        var style=owner switch
        {
            PanelContainer panel=>panel.Style as StyleBoxFlat,
            Panel panel=>panel.FindStyleBox("panel") as StyleBoxFlat,
            _=>null
        };
        if(style is null||!CanDrawRounded(owner,style)||owner.Size.X<=0||owner.Size.Y<=0)return false;

        // Find the run in already sorted paint order. Do not pull draws across interleaved
        // items or between surfaces. Nested alpha masks need a separate group stack.
        for(var ancestor=owner.Parent;ancestor is CanvasItem item;ancestor=ancestor.Parent)
            if(item.ClipChildren!=CanvasItem.ClipChildrenMode.Disabled)return false;
        int last=index;
        bool gap=false,hasChild=false;
        for(int k=0;k<_ordered.Length;k++)
        {
            var node=_ordered[k];
            if(k==index||!InCurrentSurface(node))continue;
            if(!owner.IsAncestorOf(node))
            {
                if(k>index)gap=true;
                continue;
            }
            if(node is not CanvasItem child||!child.IsVisibleInTree()||!child.IsDialogBranchVisible())continue;
            if(k<index||gap||child is BackBufferCopy {CopyMode:not BackBufferCopy.CopyModeEnum.Disabled}||
                child.ClipChildren!=CanvasItem.ClipChildrenMode.Disabled||
                child.ResolveMaterial() is not (null or CanvasItemMaterial
                    {BlendMode:CanvasItemMaterial.BlendModeEnum.Mix or CanvasItemMaterial.BlendModeEnum.PremultAlpha}))
                return false;
            last=k;hasChild=true;
        }
        if(!hasChild||owner.DrawList().Count!=0)return false;

        var surface=_surface.Transform;
        var transform=surface*owner.GetGlobalTransformWithCanvas();
        var origin=transform*style.ExpandedOffset;
        float density=MathF.Max(transform.X.Length(),transform.Y.Length());
        if(!float.IsFinite(density)||density<=0)return false;
        var mesh=style.GetRoundedMesh(owner.Size,density);
        if(mesh.Vertices.Length==0)return false;
        var parent=owner.AncestorClip();
        var visible=CanvasClipPixels(parent);
        if(visible.Empty){index=last;return true;}

        float left=float.PositiveInfinity,top=left,right=float.NegativeInfinity,bottom=right;
        foreach(var vertex in mesh.Vertices)
        {
            var p=origin+transform.X*vertex.Point.X+transform.Y*vertex.Point.Y;
            left=MathF.Min(left,p.X);top=MathF.Min(top,p.Y);
            right=MathF.Max(right,p.X);bottom=MathF.Max(bottom,p.Y);
        }
        if(!float.IsFinite(left)||!float.IsFinite(top)||!float.IsFinite(right)||!float.IsFinite(bottom))return false;
        left=MathF.Max(left,visible.X);top=MathF.Max(top,visible.Y);
        right=MathF.Min(right,visible.Right);bottom=MathF.Min(bottom,visible.Bottom);
        if(right<=left||bottom<=top){index=last;return true;}
        int x=(int)MathF.Floor(left),y=(int)MathF.Floor(top);
        int w=(int)MathF.Ceiling(right)-x,h=(int)MathF.Ceiling(bottom)-y;

        var pipeline=_assets.Program("rounded_mask",5,_canvasFormat).Handle;
        FlushCanvasQuads();
        if(Gpu.s2_clip_group_begin(_gpu,w,h)==0)throw Gpu.Fail("begin clip group");
        int format=_canvasFormat;
        UiRect? groupClip=null;
        _clipGroupOwner=owner;
        _clipGroupPixels=new UiRect(x,y,w,h);
        _canvasFormat=0;
        try
        {
            var shifted=surface with {Origin=surface.Origin-new Vector2(x,y)};
            int first=owner.ClipChildren==CanvasItem.ClipChildrenMode.Only?index+1:index;
            for(int k=first;k<=last;k++)PaintCanvasItem(_ordered[k],shifted,rect,paint,affine,ref groupClip);
            FlushCanvasQuads();
            if(Gpu.s2_clip_group_end(_gpu)==0)throw Gpu.Fail("end clip group");
        }
        finally
        {
            _clipGroupPixels=null;
            _clipGroupOwner=null;
            _canvasFormat=format;
        }
        index=last;
        if(!SetClip(parent,ref activeClip))return true;
        var mod=owner.ResolveModulation();
        float* colors=stackalloc float[8];
        SetTint(colors,style.BgColor*mod);
        SetTint(colors+4,style.BorderColor*mod);
        float* at=stackalloc float[2]{origin.X,origin.Y};
        WriteAffine(transform,affine);
        var buffer=GetRoundedBuffer(mesh);
        Gpu.s2_draw_rounded_mask(_gpu,pipeline,buffer.Handle,buffer.VertexCount,mesh.Vertices.Length,affine,at,colors,x,y,w,h);
        return true;
    }
}
