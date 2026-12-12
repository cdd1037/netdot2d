namespace Godot;

public static partial class Layout2D
{
    private static void SortFlow(HFlowContainer flow,bool singleSurface)
    {
        var children=ChildrenOf(flow);
        var minima=children.Select(Measure).Select(v=>new Vector2(MathF.Ceiling(v.X),MathF.Ceiling(v.Y))).ToArray();
        float width=MathF.Floor(flow.Size.X),y=0;
        int lines=0,i=0;
        while(i<children.Length)
        {
            int first=i++;
            float rowWidth=minima[first].X,rowHeight=minima[first].Y;
            while(i<children.Length&&rowWidth+flow.HSeparation+minima[i].X<=width)
            {
                rowWidth+=flow.HSeparation+minima[i].X;
                rowHeight=MathF.Max(rowHeight,minima[i].Y);i++;
            }
            float extra=MathF.Max(0,width-rowWidth),weight=0;
            for(int j=first;j<i;j++)if((children[j].HorizontalFlags&2)!=0)weight+=MathF.Max(0,children[j].Stretch);
            float x=weight>0?0:flow.Alignment switch
            {
                HFlowContainer.AlignmentMode.Center=>MathF.Floor(extra/2),
                HFlowContainer.AlignmentMode.End=>extra,
                _=>0
            };
            for(int j=first;j<i;j++)
            {
                float assigned=minima[j].X;
                if(weight>0&&(children[j].HorizontalFlags&2)!=0)
                    assigned+=MathF.Floor(extra*MathF.Max(0,children[j].Stretch)/weight);
                Place(children[j],new(x,y),new(assigned,rowHeight),singleSurface);
                x+=assigned+flow.HSeparation;
            }
            lines++;y+=rowHeight+(i<children.Length?flow.VSeparation:0);
        }
        foreach(var child in flow.Children)if(child is not Control)Walk(child,flow.Size,false,singleSurface);
        flow.UpdateWrap(y,lines);
    }
}
