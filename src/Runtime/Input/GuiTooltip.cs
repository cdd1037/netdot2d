using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private double _tooltipDelay=.5,_tooltipTime;
    private bool _tooltipSuppressed;
    private Control? _tooltipTarget;
    private Vector2 _tooltipAt;
    private string _tooltipValue="";
    private CanvasLayer? _tooltipLayer;
    private PanelContainer? _tooltipFrame;
    private Viewport? _tooltipOwner;
    private Vector2 _tooltipBounds;

    private bool IsTooltipBranch(Control control)=>_tooltipLayer?.IsAncestorOf(control)==true;
    private void TickTooltip(double delta)
    {
        if(_tree is not {} tree||_hoverWindowPoint is not {} windowPoint||_input.MouseMask!=0)
        {ResetTooltip();return;}
        var owner=InputViewport;
        if(owner.GuiIsDragging()){ResetTooltip();return;}
        Vector2 point=WindowToCanvas(windowPoint);
        var hoveredView=owner;
        Vector2 hoveredPoint=point;
        if(TrySubview(_hoverSubviewContainer,out var sub,out var toSubview))
        {
            hoveredView=sub;
            hoveredPoint=toSubview*point;
        }

        Control? target=null;string caption="";
        for(int i=_hovered.Count-1;i>=0;i--)
        {
            var candidate=_hovered[i];
            if(candidate.GetViewport()!=hoveredView||!candidate.IsInsideTree()||!candidate.IsVisibleInTree()||
                !tree.AllowsModalInput(candidate))continue;
            var text=candidate._GetTooltip(candidate.CanvasToLocal(hoveredPoint));
            if(string.IsNullOrWhiteSpace(text))continue;
            target=candidate;caption=text;break;
        }
        if(target is null){ResetTooltip();return;}
        if(target!=_tooltipTarget||caption!=_tooltipValue||owner!=_tooltipOwner||
           _tooltipLayer is { } existing&&existing.GetTree()!=tree)
        {
            ResetTooltip();_tooltipTarget=target;_tooltipValue=caption;_tooltipAt=point;_tooltipOwner=owner;
        }
        else if(_tooltipLayer is null&&point.DistanceSquaredTo(_tooltipAt)>9)
        {_tooltipAt=point;_tooltipTime=0;}

        var bounds=owner.GetVisibleRect().Size;
        if(_tooltipFrame is {} shown)
        {
            if(bounds!=_tooltipBounds)PlaceTooltip(shown,owner,point,bounds);
            return;
        }
        if(_tooltipSuppressed)return;
        _tooltipTime+=Math.Clamp(delta,0,.25);
        if(_tooltipTime<_tooltipDelay)return;
        var content=target._MakeCustomTooltip(caption);
        if(!target.IsInsideTree()||!target.IsVisibleInTree()||owner.GetTree()!=tree)
        {
            if(content is {IsFreed:false}&&!content.IsInsideTree()&&content.Parent is null)content.Free();
            ResetTooltip();
            return;
        }
        if(content is not null)
        {
            if(content.GetParent() is not null||content.IsFreed)
                throw new InvalidOperationException("a custom tooltip must return a new unattached Control");
            if(!content.Visible)
            {
                content.Free();
                _tooltipSuppressed=true;
                return;
            }
        }
        var layer=new CanvasLayer {Name="TooltipLayer",Layer=9_500};
        // The visual parent is an overlay, but the theme still comes from the
        // hovered control and its ancestors, including across a SubViewport.
        var frame=new PanelContainer {Name="TooltipFrame",ThemeParent=target,ThemeTypeVariation="TooltipPanel",
            MouseFilter=Control.MouseFilterEnum.Ignore,MouseBehaviorRecursive=Control.MouseBehaviorRecursiveEnum.Disabled,
            ClipContents=true};
        content??=new Label {Text=caption,ThemeTypeVariation="TooltipLabel",MouseFilter=Control.MouseFilterEnum.Ignore};
        // Render in the window that owns the pointer, with placement in its logical canvas.
        // A SubViewport still queries the control in that view's coordinates.
        _tooltipLayer=layer;_tooltipFrame=frame;
        frame.AddChild(content);layer.AddChild(frame);owner.AddChild(layer);
        RefreshTree();
        PlaceTooltip(frame,owner,point,bounds);
    }

    private void PlaceTooltip(PanelContainer frame,Viewport owner,Vector2 point,Vector2 bounds)
    {
        _tooltipBounds=bounds;
        var min=frame.GetCombinedMinimumSize();
        var size=new Vector2(Math.Min(bounds.X,Math.Max(1,min.X)),Math.Min(bounds.Y,Math.Max(1,min.Y)));
        var at=point+new Vector2(12,18);
        if(at.Y+size.Y>bounds.Y)at.Y=point.Y-size.Y-10;
        frame.Position=new(Math.Clamp(at.X,0,Math.Max(0,bounds.X-size.X)),
            Math.Clamp(at.Y,0,Math.Max(0,bounds.Y-size.Y)));
        frame.Size=size;Layout2D.Arrange(owner,bounds);
    }
    private void ResetTooltip()
    {
        _tooltipTarget=null;_tooltipOwner=null;_tooltipFrame=null;_tooltipTime=0;_tooltipValue="";_tooltipSuppressed=false;
        if(_tooltipLayer is not {} layer)return;
        _tooltipLayer=null;layer.Free();
    }
}
