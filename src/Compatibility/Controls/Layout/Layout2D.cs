namespace Godot;

public static partial class Layout2D
{
    public static void Arrange(Node root,Vector2 viewport)=>Arrange(root,viewport,false);
    internal static void ArrangeSurface(Window window,Vector2 viewport)=>Arrange(window,viewport,true);
    private static void Arrange(Node root,Vector2 viewport,bool singleSurface)
    {
        // A flow obtains its width from its parent; measured row height then travels back up.
        for(int pass=0;pass<4;pass++)
        {
            long before=HFlowContainer.WrapRevision;
            if(singleSurface)
            {
                foreach(var child in root.Children)Walk(child,viewport,false,singleSurface);
            }
            else Walk(root,viewport,false,singleSurface);
            if(before==HFlowContainer.WrapRevision)break;
        }
    }
    private static void Walk(Node node,Vector2 space,bool boxManaged,bool singleSurface)
    {
        if(node is PopupPanel popup)
        {
            popup.ArrangeEmbedded(popup.GetViewport()?.GetVisibleRect().Size??space,Measure,(control,at,size)=>
            {
                control.SetLayoutPosition(at);control.SetLayoutSize(size);Walk(control,size,true,singleSurface);
            });
            return;
        }
        if(node is AcceptDialog dialog)
        {
            dialog.ArrangeEmbedded(dialog.GetViewport()?.GetVisibleRect().Size??space,Measure,(control,at,size)=>
            {
                control.SetLayoutPosition(at);control.SetLayoutSize(size);Walk(control,size,true,singleSurface);
            });
            return;
        }
        if(node is SubViewport viewport)
        {
            var size=viewport.GetVisibleRect().Size;
            foreach(var child in viewport.Children)Walk(child,size,false,singleSurface);
            return;
        }
        if(node is Window {UsesNativeSurface:true} native)
        {
            if(singleSurface)return;
            Vector2 dimensions=native.GetVisibleRect().Size;
            if(native.Visible)foreach(var child in native.GetChildren())Walk(child,dimensions,false,singleSurface);
            return;
        }
        if(node is Window {ManagedEmbedded:true} window)
        {
            window.ArrangeWindow((control,at,size)=>
            {
                control.SetLayoutPosition(at);control.SetLayoutSize(size);Walk(control,size,true,singleSurface);
            },(child,size)=>Walk(child,size,false,singleSurface));
            return;
        }
        if(node is Control c)
        {
            if(!boxManaged&&c is not ScrollBar {ManagedByOwner:true})ArrangeAnchored(c,space);
            space=c.Size;
            if(c is SubViewportContainer container&&container.ChildViewport is {} rendered)
                container.UpdateChildSize(rendered);
            if(node is ScrollContainer scroll){SortScroll(scroll,singleSurface);scroll.NotifySortChildren();return;}
            if(node is HSplitContainer split){SortSplit(split,singleSurface);return;}
            if(node is HFlowContainer flow){SortFlow(flow,singleSurface);return;}
            if(node is TabContainer tabs)
            {
                if(tabs.GetCurrentTabControl() is {} page)
                {
                    var margins=tabs.Body?.GetMinimumSize()??default;
                    var offset=tabs.Body?.GetOffset()??default;
                    var header=new Vector2(0,tabs.HeaderHeight);
                    page.SetLayoutPosition(offset+new Vector2(0,tabs.ContentTop));
                    page.SetLayoutSize(Max(Measure(page),tabs.Size-margins-header));
                    Walk(page,page.Size,true,singleSurface);
                }
                foreach(var child in tabs.Children)if(child is not Control)Walk(child,tabs.Size,false,singleSurface);
                return;
            }
            if(node is BoxContainer box){Sort(box,singleSurface);return;}
            if(node is MarginContainer or CenterContainer or GridContainer or PanelContainer){SortCommon(c,singleSurface);return;}
        }
        foreach(var child in node.Children)Walk(child,space,false,singleSurface);
    }
    internal static void ArrangeAnchored(Control c,Vector2 space)
    {
        var a=c.Anchors;var o=c.Offsets;var min=Measure(c);
        var left=a[0]*space.X+o[0];var top=a[1]*space.Y+o[1];
        float rawW=a[2]*space.X+o[2]-left,rawH=a[3]*space.Y+o[3]-top;
        float w=Math.Max(min.X,rawW),h=Math.Max(min.Y,rawH);
        static float Shift(Control.GrowDirection dir,float added)=>dir==Control.GrowDirection.Begin?added:dir==Control.GrowDirection.Both?added/2:0;
        c.SetLayoutPosition(new(left-Shift(c.GrowHorizontal,w-rawW),top-Shift(c.GrowVertical,h-rawH)));
        c.SetLayoutSize(new(w,h));
    }
    internal static Vector2 Measure(Control node)
    {
        var size=MeasureCore(node);
        node.TrackMinimum(size);
        return size;
    }
    private static Vector2 MeasureCore(Control node)
    {
        if(node is ScrollContainer scroll)return Max(node.Minimum,MeasureScroll(scroll));
        if(node is HSplitContainer split)
        {
            float x=0,y=0;int paneCount=0;
            foreach(var pane in ChildrenOf(split))
            {
                var min=Measure(pane);x+=min.X;y=MathF.Max(y,min.Y);paneCount++;
            }
            return Max(node.Minimum,new(x+Math.Max(0,paneCount-1)*split.Separation,y));
        }
        if(node is TabContainer tabs)
        {
            var min=Vector2.Zero;
            foreach(var page in tabs.Pages)
                if(page.Visible||tabs.UseHiddenTabsForMinSize)min=Max(min,Measure(page));
            return Max(node.Minimum,min+(tabs.Body?.GetMinimumSize()??default)+new Vector2(0,tabs.HeaderHeight));
        }
        if(node is HFlowContainer flow)
        {
            float width=0;foreach(var child in ChildrenOf(flow))width=MathF.Max(width,Measure(child).X);
            return Max(node.Minimum,new(width,flow.MeasuredHeight));
        }
        if(node is not BoxContainer box)
            return Max(node.Minimum,node.Intrinsic);
        float main=0,cross=0;int count=0;
        foreach(var child in ChildrenOf(box))
        {
            var min=Measure(child);main+=Axis(min,box.Vertical);
            cross=Math.Max(cross,Axis(min,!box.Vertical));count++;
        }
        if(count>1) main+=(count-1)*box.Separation;
        var v=Point(main,cross,box.Vertical);
        return new(Math.Max(v.X,box.Minimum.X),Math.Max(v.Y,box.Minimum.Y));
    }
    private static void SortSplit(HSplitContainer split,bool singleSurface)
    {
        var panes=ChildrenOf(split).ToArray();
        if(panes.Length<2)
        {
            split.ClearGrip();
            if(panes.Length==1)Place(panes[0],Vector2.Zero,split.Size,singleSurface);
            return;
        }
        if(panes.Length>2)throw new NotSupportedException("only a two-pane HSplitContainer is supported");
        float left=split.Repartition(panes[0],panes[1],Measure(panes[0]).X,Measure(panes[1]).X);
        float rightStart=left+split.Separation;
        Place(panes[0],Vector2.Zero,new(left,split.Size.Y),singleSurface);
        Place(panes[1],new(rightStart,0),new(MathF.Max(0,split.Size.X-rightStart),split.Size.Y),singleSurface);
    }
    private static Vector2 ScrollContent(ScrollContainer scroll)
    {
        Vector2 size=default;
        foreach(var child in ChildrenOf(scroll))size=Max(size,Measure(child));
        return size;
    }
    private static Vector2 MeasureScroll(ScrollContainer scroll)
    {
        var c=ScrollContent(scroll);
        var h=scroll.HorizontalScrollMode;var v=scroll.VerticalScrollMode;
        float minX=h is ScrollContainer.ScrollMode.Disabled or ScrollContainer.ScrollMode.MaximizeFirst?c.X:0;
        float minY=v is ScrollContainer.ScrollMode.Disabled or ScrollContainer.ScrollMode.MaximizeFirst?c.Y:0;
        if(minX>0&&(ScrollContainer.Shows(v,c.Y,scroll.Size.Y)||v==ScrollContainer.ScrollMode.Reserve))minX+=scroll.VThickness+scroll.HSeparation;
        if(minY>0&&(ScrollContainer.Shows(h,c.X,scroll.Size.X)||h==ScrollContainer.ScrollMode.Reserve))minY+=scroll.HThickness+scroll.VSeparation;
        return new Vector2(minX,minY)+scroll.PanelMinimum;
    }
    private static void SortScroll(ScrollContainer scroll,bool singleSurface)
    {
        scroll.SetExtents(ScrollContent(scroll));
        foreach(var child in ChildrenOf(scroll))
        {
            var m=Measure(child);
            var room=new Vector2((child.HorizontalFlags&2)!=0?Math.Max(m.X,scroll.ViewSize.X):m.X,
                (child.VerticalFlags&2)!=0?Math.Max(m.Y,scroll.ViewSize.Y):m.Y);
            Place(child,scroll.ViewBox.Position-new Vector2(scroll.ScrollHorizontal,scroll.ScrollVertical),room,singleSurface);
        }
    }
    private static float Axis(Vector2 v,bool vertical)=>vertical?v.Y:v.X;
    private static Vector2 Point(float main,float cross,bool vertical)=>vertical?new(cross,main):new(main,cross);
    private static int Flags(Control c,bool vertical)=>vertical?c.VerticalFlags:c.HorizontalFlags;

    private static void Sort(BoxContainer b,bool singleSurface)
    {
        var children=ChildrenOf(b);
        int count=children.Length;
        if(count==0)return;
        var minima=children.Select(Measure).ToArray();
        var lengths=minima.Select(v=>Axis(v,b.Vertical)).ToArray();
        var expandable=children.Select(c=>(Flags(c,b.Vertical)&2)!=0 && c.Stretch>0).ToArray();
        float span=Axis(b.Size,b.Vertical)-b.Separation*(count-1);
        float available=Math.Max(span,lengths.Sum());
        // Pool flexible space; remove children whose share would violate their minimum.
        while(true)
        {
            float pool=available,weight=0;
            for(int i=0;i<count;i++){if(expandable[i])weight+=children[i].Stretch;else pool-=lengths[i];}
            if(weight<=0)break;
            bool retry=false;
            for(int i=0;i<count;i++)
                if(expandable[i]&&pool*children[i].Stretch/weight<lengths[i])
                {expandable[i]=false;retry=true;}
            if(retry)continue;
            float remainder=0;
            for(int i=0;i<count;i++)if(expandable[i])
            {
                float raw=pool*children[i].Stretch/weight+remainder;
                lengths[i]=MathF.Floor(raw+0.0001f);remainder=raw-lengths[i];
            }
            break;
        }
        float spare=Math.Max(0,MathF.Floor(span)-lengths.Sum());
        float cursor=b.Alignment switch {BoxContainer.AlignmentMode.Center=>MathF.Floor(spare/2),BoxContainer.AlignmentMode.End=>spare,_=>0};
        for(int order=0;order<count;order++)
        {
            int i=b.ReverseSort?count-1-order:order;
            var c=children[i];var m=minima[i];
            float cross=MathF.Floor(Axis(b.Size,!b.Vertical));
            var mainFit=Fit(lengths[i],Axis(m,b.Vertical),Flags(c,b.Vertical));
            var crossFit=Fit(cross,Axis(m,!b.Vertical),Flags(c,!b.Vertical));
            c.SetLayoutPosition(Point(cursor+mainFit.Offset,crossFit.Offset,b.Vertical));
            c.SetLayoutSize(Point(mainFit.Size,crossFit.Size,b.Vertical));
            Walk(c,c.Size,true,singleSurface);
            cursor+=lengths[i]+b.Separation;
        }
        foreach(var child in b.Children)if(child is not Control)Walk(child,b.Size,false,singleSurface);
    }
    private static (float Offset,float Size) Fit(float room,float min,int flags)=>(flags&1)!=0?(0,Math.Max(room,min)):
        (flags&8)!=0?(room-min,min):(flags&4)!=0?(MathF.Floor((room-min)/2),min):(0,min);
}
