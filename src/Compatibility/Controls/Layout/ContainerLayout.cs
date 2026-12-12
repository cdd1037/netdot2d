namespace Godot;

public static partial class Layout2D
{
    private static Vector2 Max(Vector2 a,Vector2 b)=>new(Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
    private static Control[] ChildrenOf(Control parent)=>parent.Children.OfType<Control>().Where(x=>x.Visible).ToArray();
    internal static Vector2 MeasureGrid(GridContainer grid)
    {
        var (col,row,_,_)=Grid(grid,ChildrenOf(grid));
        return new(col.Sum()+Math.Max(0,col.Length-1)*grid.HSeparation,row.Sum()+Math.Max(0,row.Length-1)*grid.VSeparation);
    }
    internal static Vector2 MeasureLargestChild(Control node)
    {
        Vector2 max=default;
        foreach(var child in node.Children)
            if(child is Control {Visible:true} control)max=Max(max,Measure(control));
        return max;
    }
    private static (float[] Col,float[] Row,bool[] X,bool[] Y) Grid(GridContainer grid,Control[] children,bool arrange=false)
    {
        int columns=Math.Min(children.Length,grid.Columns),rows=(children.Length+grid.Columns-1)/grid.Columns;
        int slotColumns=arrange?grid.Columns:columns;
        var col=new float[slotColumns];var row=new float[rows];
        var x=new bool[slotColumns];var y=new bool[rows];
        for(int i=columns;i<slotColumns;i++)x[i]=true;
        for(int i=0;i<children.Length;i++)
        {
            int a=i%grid.Columns,b=i/grid.Columns;
            var child=children[i];var min=Measure(child);
            // Godot reports integer track minima but rounds up when assigning child slots.
            float width=arrange?MathF.Ceiling(min.X):MathF.Truncate(min.X);
            float height=arrange?MathF.Ceiling(min.Y):MathF.Truncate(min.Y);
            col[a]=Math.Max(col[a],width);row[b]=Math.Max(row[b],height);
            x[a]|=(child.HorizontalFlags&2)!=0;y[b]|=(child.VerticalFlags&2)!=0;
        }
        return (col,row,x,y);
    }
    private static void FillGrid(float[] tracks,bool[] flex,float space)
    {
        int count=flex.Count(v=>v);
        for(int i=0;i<tracks.Length;i++)if(!flex[i])space-=tracks[i];
        while(count>0)
        {
            int largest=-1;
            for(int i=0;i<tracks.Length;i++)if(flex[i]&&(largest<0||tracks[i]>tracks[largest]))largest=i;
            if(tracks[largest]<=space/count)break;
            flex[largest]=false;space-=tracks[largest];count--;
        }
        if(count==0)return;
        float baseSize=MathF.Floor(space/count);
        int rest=(int)MathF.Floor(space-baseSize*count);
        for(int i=0;i<tracks.Length;i++)if(flex[i])tracks[i]=baseSize+(rest-->0?1:0);
    }
    private static void Place(Control child,Vector2 at,Vector2 room,bool singleSurface)
    {
        var min=Measure(child);
        var x=Fit(room.X,min.X,child.HorizontalFlags);
        var y=Fit(room.Y,min.Y,child.VerticalFlags);
        child.SetLayoutPosition(at+new Vector2(x.Offset,y.Offset));
        child.SetLayoutSize(new(x.Size,y.Size));
        Walk(child,child.Size,true,singleSurface);
    }
    private static void SortCommon(Control parent,bool singleSurface)
    {
        var children=ChildrenOf(parent);
        if(parent is MarginContainer m)
        {
            var room=parent.Size-m.MarginSize;
            foreach(var child in children)Place(child,new(m.MarginLeft,m.MarginTop),room,singleSurface);
        }
        else if(parent is PanelContainer panel)
        {
            var style=panel.Style;
            var room=parent.Size-style.GetMinimumSize();
            foreach(var child in children)Place(child,style.GetOffset(),room,singleSurface);
        }
        else if(parent is CenterContainer c)
        {
            foreach(var child in children)
            {
                var min=Measure(child);
                var at=((c.UseTopLeft?default:parent.Size)-min)*.5f;
                Place(child,new(MathF.Floor(at.X),MathF.Floor(at.Y)),min,singleSurface);
            }
        }
        else if(parent is GridContainer g&&children.Length!=0)
        {
            var (col,row,x,y)=Grid(g,children,arrange:true);
            FillGrid(col,x,MathF.Floor(parent.Size.X)-g.HSeparation*(Math.Min(children.Length,g.Columns)-1));
            FillGrid(row,y,MathF.Floor(parent.Size.Y)-g.VSeparation*(row.Length-1));
            float left=0,top=0;
            for(int i=0;i<children.Length;i++)
            {
                int a=i%g.Columns,b=i/g.Columns;
                if(a==0&&b>0){left=0;top+=row[b-1]+g.VSeparation;}
                Place(children[i],new(left,top),new(col[a],row[b]),singleSurface);
                left+=col[a]+g.HSeparation;
            }
        }
        foreach(var child in parent.Children)if(child is not Control)Walk(child,parent.Size,false,singleSurface);
    }
}
