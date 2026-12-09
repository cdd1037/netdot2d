namespace Godot;

public static partial class Layout2D
{
    private static Vector2 Max(Vector2 a,Vector2 b)=>new(Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
    private static Control[] ChildrenOf(Control parent)=>parent.Children.OfType<Control>().Where(x=>x.Visible).ToArray();
    private static Vector2 MeasureCommon(Control node)
    {
        if(node is CenterContainer {UseTopLeft:true})return default;
        if(node is not (MarginContainer or CenterContainer or GridContainer or PanelContainer))return node.Intrinsic;
        var children=ChildrenOf(node);
        if(node is GridContainer g)
        {
            var (col,row,_,_)=Grid(g,children);
            return new(col.Sum()+Math.Max(0,col.Length-1)*g.HSeparation,row.Sum()+Math.Max(0,row.Length-1)*g.VSeparation);
        }
        Vector2 max=default;
        foreach(var child in children)max=Max(max,Measure(child));
        if(node is MarginContainer m)max+=new Vector2(m.MarginLeft+m.MarginRight,m.MarginTop+m.MarginBottom);
        if(node is PanelContainer panel)max+=panel.Style.GetMinimumSize();
        return max;
    }
    private static (float[] Col,float[] Row,bool[] X,bool[] Y) Grid(GridContainer grid,Control[] children,bool full=false)
    {
        int columns=Math.Min(children.Length,grid.Columns),rows=(children.Length+grid.Columns-1)/grid.Columns;
        int slotColumns=full?grid.Columns:columns;
        var col=new float[slotColumns];var row=new float[rows];
        var x=new bool[slotColumns];var y=new bool[rows];
        for(int i=columns;i<slotColumns;i++)x[i]=true;
        for(int i=0;i<children.Length;i++)
        {
            int a=i%grid.Columns,b=i/grid.Columns;
            var child=children[i];var min=Measure(child);
            col[a]=Math.Max(col[a],MathF.Ceiling(min.X));row[b]=Math.Max(row[b],MathF.Ceiling(min.Y));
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
    private static void Place(Control child,Vector2 at,Vector2 room)
    {
        var min=Measure(child);
        var x=Fit(room.X,min.X,child.HorizontalFlags);
        var y=Fit(room.Y,min.Y,child.VerticalFlags);
        child.SetLayoutPosition(at+new Vector2(x.Offset,y.Offset));
        child.SetLayoutSize(new(x.Size,y.Size));
        Walk(child,child.Size,true);
    }
    private static void SortCommon(Control parent)
    {
        var children=ChildrenOf(parent);
        if(parent is MarginContainer m)
        {
            var room=parent.Size-new Vector2(m.MarginLeft+m.MarginRight,m.MarginTop+m.MarginBottom);
            foreach(var child in children)Place(child,new(m.MarginLeft,m.MarginTop),room);
        }
        else if(parent is PanelContainer panel)
        {
            var style=panel.Style;
            var room=parent.Size-style.GetMinimumSize();
            foreach(var child in children)Place(child,style.GetOffset(),room);
        }
        else if(parent is CenterContainer c)
        {
            foreach(var child in children)
            {
                var min=Measure(child);
                var at=((c.UseTopLeft?default:parent.Size)-min)*.5f;
                Place(child,new(MathF.Floor(at.X),MathF.Floor(at.Y)),min);
            }
        }
        else if(parent is GridContainer g&&children.Length!=0)
        {
            var (col,row,x,y)=Grid(g,children,true);
            FillGrid(col,x,MathF.Floor(parent.Size.X)-g.HSeparation*(Math.Min(children.Length,g.Columns)-1));
            FillGrid(row,y,MathF.Floor(parent.Size.Y)-g.VSeparation*(row.Length-1));
            float left=0,top=0;
            for(int i=0;i<children.Length;i++)
            {
                int a=i%g.Columns,b=i/g.Columns;
                if(a==0&&b>0){left=0;top+=row[b-1]+g.VSeparation;}
                Place(children[i],new(left,top),new(col[a],row[b]));
                left+=col[a]+g.HSeparation;
            }
        }
        foreach(var child in parent.Children)if(child is not Control)Walk(child,parent.Size,false);
    }
}
