using Godot;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class PlayerHost
{
    private double _tooltipDelay=.5,_tooltipTime;
    private Control? _tooltipTarget;
    private Vector2 _tooltipAt;
    private string _tooltipValue="";
    private CanvasLayer? _tooltipLayer;

    private bool IsTooltipBranch(Control control)=>_tooltipLayer?.IsAncestorOf(control)==true;
    private void TickTooltip(double delta)
    {
        if(_tree is not {} tree||_hoverWindowPoint is not {} windowPoint||_input.MouseMask!=0||tree.Root.GuiIsDragging())
        {ResetTooltip();return;}
        Vector2 point=WindowToCanvas(windowPoint);
        Control? target=null;string caption="";
        for(int i=_hovered.Count-1;i>=0;i--)
        {
            var candidate=_hovered[i];
            if(!candidate.IsInsideTree()||!candidate.IsVisibleInTree()||!tree.AllowsModalInput(candidate))continue;
            var text=candidate._GetTooltip(candidate.CanvasToLocal(point));
            if(string.IsNullOrWhiteSpace(text))continue;
            target=candidate;caption=text;break;
        }
        if(target is null){ResetTooltip();return;}
        if(target!=_tooltipTarget||caption!=_tooltipValue)
        {
            ResetTooltip();_tooltipTarget=target;_tooltipValue=caption;_tooltipAt=point;
        }
        else if(_tooltipLayer is null&&point.DistanceSquaredTo(_tooltipAt)>9)
        {_tooltipAt=point;_tooltipTime=0;}
        if(_tooltipLayer is not null)return;
        _tooltipTime+=Math.Clamp(delta,0,.25);
        if(_tooltipTime<_tooltipDelay)return;
        var content=target._MakeCustomTooltip(caption);
        if(!target.IsInsideTree()||!target.IsVisibleInTree())return;
        var layer=new CanvasLayer {Name="TooltipLayer",Layer=9_500};
        var frame=new PanelContainer {Name="TooltipFrame",Theme=target.NearestTheme(),MouseFilter=Control.MouseFilterEnum.Ignore,
            MouseBehaviorRecursive=Control.MouseBehaviorRecursiveEnum.Disabled,ClipContents=true};
        if(content is null)
        {
            frame.AddThemeStyleboxOverride("panel",new StyleBoxFlat
            {
                BgColor=new(.10f,.11f,.15f,.98f),BorderColor=new(.4f,.43f,.51f),
                BorderWidthTop=1,BorderWidthLeft=1,BorderWidthBottom=1,BorderWidthRight=1,
                ContentMarginTop=5,ContentMarginBottom=5,ContentMarginLeft=8,ContentMarginRight=8
            });
            content=new Label {Text=caption,MouseFilter=Control.MouseFilterEnum.Ignore};
        }
        else
        {
            if(content.GetParent() is not null||content.IsFreed)
                throw new InvalidOperationException("a custom tooltip must return a new unattached Control");
            frame.AddThemeStyleboxOverride("panel",new StyleBoxEmpty());
        }
        _tooltipLayer=layer;frame.AddChild(content);layer.AddChild(frame);tree.Root.AddChild(layer);
        RefreshTree();
        var min=frame.GetCombinedMinimumSize();var bounds=tree.ViewportSize;
        var size=new Vector2(Math.Min(bounds.X,Math.Max(1,min.X)),Math.Min(bounds.Y,Math.Max(1,min.Y)));
        var at=point+new Vector2(12,18);
        if(at.Y+size.Y>bounds.Y)at.Y=point.Y-size.Y-10;
        frame.Position=new(Math.Clamp(at.X,0,Math.Max(0,bounds.X-size.X)),
            Math.Clamp(at.Y,0,Math.Max(0,bounds.Y-size.Y)));
        frame.Size=size;Layout2D.Arrange(tree.Root,bounds);
    }
    private void ResetTooltip()
    {
        _tooltipTarget=null;_tooltipTime=0;_tooltipValue="";
        if(_tooltipLayer is not {} layer)return;
        _tooltipLayer=null;layer.Free();
    }
}
