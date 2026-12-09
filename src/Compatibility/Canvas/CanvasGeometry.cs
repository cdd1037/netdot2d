namespace Godot;

public partial class CanvasItem
{
    public readonly record struct SolidVertex(Vector2 Point,float Coverage=1f);

    public void DrawPolyline(Vector2[] points,Color color,float width=-1,bool antialiased=false)
    {
        RequireDraw();
        if(!float.IsFinite(width))throw new ArgumentOutOfRangeException(nameof(width));
        if(width==0)return;
        var path=Clean(points).ToList();
        if(width<0)
        {
            if(path.Count>=2)RecordThinStroke(path.Select(point=>new SolidVertex(point)).ToArray(),color);
            return;
        }
        bool closed=path.Count>2&&path[^1].DistanceSquaredTo(path[0])<=1e-8f;
        if(closed)path.RemoveAt(path.Count-1);
        if(path.Count<2)return;
        if(path.Count<3)closed=false;
        var verts=new List<SolidVertex>();
        float core=width;
        const float feather=1.25f;
        antialiased &= width>0;
        if(antialiased)
        {
            if(core<=2*feather)core*=.5f;
            else if(core<=4*feather)
            {
                float weight=(core-2*feather)/(2*feather);
                core=core*.5f+(core*.5f-feather*.5f)*weight;
            }
            else core-=feather*.5f;
        }
        float half=core*.5f,fringe=feather*MathF.Min(1,core);
        for(int i=0;i<(closed?path.Count:path.Count-1);i++)
        {
            int j=(i+1)%path.Count;
            var a=path[i];var b=path[j];
            var na=Join(path,i,closed)*half;var nb=Join(path,j,closed)*half;
            Quad(verts,a+na,b+nb,b-nb,a-na);
            if(!antialiased)continue;
            var aa=Join(path,i,closed)*fringe;var ab=Join(path,j,closed)*fringe;
            Quad(verts,a+na+aa,b+nb+ab,b+nb,a+na,0,0,1,1);
            Quad(verts,a-na-aa,b-nb-ab,b-nb,a-na,0,0,1,1);
            if(!closed&&i==0)
            {
                var d=Unit(b-a)*fringe;
                Quad(verts,a-na-d,a+na-d,a+na,a-na,0,0,1,1);
            }
            if(!closed&&j==path.Count-1)
            {
                var d=Unit(b-a)*fringe;
                Quad(verts,b-nb+d,b+nb+d,b+nb,b-nb,0,0,1,1);
            }
        }
        RecordSolid(verts,color);
    }

    public void DrawArc(Vector2 center,float radius,float startAngle,float endAngle,int pointCount,Color color,float width=-1,bool antialiased=false)
    {
        RequireDraw();
        if(!float.IsFinite(radius)||!float.IsFinite(startAngle)||!float.IsFinite(endAngle)||radius<0||pointCount is <2 or >4096)
            throw new ArgumentOutOfRangeException(nameof(pointCount));
        if(radius==0||startAngle==endAngle)return;
        float span=Math.Clamp(endAngle-startAngle,-MathF.Tau,MathF.Tau);
        var points=new Vector2[pointCount];
        for(int i=0;i<points.Length;i++)
        {
            float angle=startAngle+span*i/(points.Length-1);
            points[i]=center+new Vector2(MathF.Cos(angle),MathF.Sin(angle))*radius;
        }
        if(MathF.Abs(span)==MathF.Tau&&points.Length>=4)points[^1]=points[0];
        DrawPolyline(points,color,width,antialiased);
    }

    public void DrawCircle(Vector2 position,float radius,Color color,bool filled=true,float width=-1,bool antialiased=false)
    {
        RequireDraw();
        if(!float.IsFinite(radius)||radius<0)throw new ArgumentOutOfRangeException(nameof(radius));
        if(radius==0)return;
        const int count=64;
        if(!filled){DrawArc(position,radius,0,MathF.Tau,count+1,color,width,antialiased);return;}
        var points=new Vector2[count];
        var tris=new List<SolidVertex>(count*(antialiased?9:3));
        for(int i=0;i<count;i++)
        {
            float angle=MathF.Tau*i/count;
            points[i]=new(MathF.Cos(angle),MathF.Sin(angle));
        }
        for(int i=0;i<count;i++)
        {
            var a=points[i];var b=points[(i+1)%count];
            var pa=position+a*radius;var pb=position+b*radius;
            Triangle(tris,position,pa,pb);
            if(antialiased)Quad(tris,pa,pb,pb+b,pa+a,1,1,0,0);
        }
        RecordSolid(tris,color);
    }

    public void DrawColoredPolygon(Vector2[] points,Color color,Vector2[]? uvs=null,Texture2D? texture=null)
    {
        RequireDraw();
        if(texture is not null||uvs is {Length:>0})throw new NotSupportedException("textured canvas polygons");
        var path=Clean(points).ToList();
        if(path.Count>2&&path[0]==path[^1])path.RemoveAt(path.Count-1);
        for(int i=path.Count-1;i>=0&&path.Count>2;i--)
        {
            var a=path[(i+path.Count-1)%path.Count];var b=path[i];var c=path[(i+1)%path.Count];
            if(MathF.Abs(Cross(b-a,c-b))<=1e-6f&&Dot(b-a,c-b)>0)path.RemoveAt(i);
        }
        if(path.Count<3)return;
        float area=0;
        for(int i=1;i<path.Count-1;i++)area+=Cross(path[i]-path[0],path[i+1]-path[0]);
        if(MathF.Abs(area)<=1e-6f)return;
        if(area<0)path.Reverse();
        List<SolidVertex> triangles=[];
        var active=Enumerable.Range(0,path.Count).ToList();
        while(active.Count>3)
        {
            bool ear=false;
            for(int j=0;j<active.Count;j++)
            {
                var a=path[active[(j+active.Count-1)%active.Count]];var b=path[active[j]];var c=path[active[(j+1)%active.Count]];
                if(Cross(b-a,c-a)<=1e-6f)continue;
                if(active.Any(k=>path[k]!=a&&path[k]!=b&&path[k]!=c&&Inside(path[k],a,b,c)))continue;
                Triangle(triangles,a,b,c);active.RemoveAt(j);ear=true;break;
            }
            if(!ear)return; // Self intersections and degenerate contours have no defined solid fill.
        }
        Triangle(triangles,path[active[0]],path[active[1]],path[active[2]]);
        RecordSolid(triangles,color);
    }

    private void RequireDraw()
    {
        if(!_drawing)throw new InvalidOperationException("geometry is only available during the canvas draw callbacks");
    }
    private void RecordThinStroke(SolidVertex[] vertices,Color color)
    {
        if(color.A>0)(_rectangles??=[]).Add(new(default,color,true,0,LocalTransform:_drawTransform,
            Geometry:vertices,ThinStroke:true));
    }
    private void RecordSolid(List<SolidVertex> verts,Color color)
    {
        if(verts.Count>0&&color.A>0)
            (_rectangles??=[]).Add(new(default,color,true,0,LocalTransform:_drawTransform,Geometry:verts.ToArray()));
    }
    private static IEnumerable<Vector2> Clean(Vector2[] points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if(points.Length>4096)throw new ArgumentOutOfRangeException(nameof(points));
        Vector2? last=null;
        foreach(var p in points)
        {
            if(!float.IsFinite(p.X)||!float.IsFinite(p.Y))throw new ArgumentOutOfRangeException(nameof(points));
            if(last is {} old&&p.DistanceSquaredTo(old)<=1e-8f)continue;
            last=p;yield return p;
        }
    }
    private static Vector2 Join(List<Vector2> path,int i,bool closed)
    {
        int n=path.Count;
        var incoming=i==0&&!closed?Unit(path[1]-path[0]):Unit(path[i]-path[(i+n-1)%n]);
        var outgoing=i==n-1&&!closed?incoming:Unit(path[(i+1)%n]-path[i]);
        var a=new Vector2(-incoming.Y,incoming.X);var b=new Vector2(-outgoing.Y,outgoing.X);
        float denom=1+Dot(a,b);
        if(denom<=1e-6f)return b;
        var join=(a+b)/denom;
        float length=MathF.Sqrt(Dot(join,join));
        return length>3?join*(3/length):join;
    }
    private static Vector2 Unit(Vector2 v)=>v/MathF.Sqrt(Dot(v,v));
    private static float Dot(Vector2 a,Vector2 b)=>a.X*b.X+a.Y*b.Y;
    private static float Cross(Vector2 a,Vector2 b)=>a.X*b.Y-a.Y*b.X;
    private static bool Inside(Vector2 p,Vector2 a,Vector2 b,Vector2 c)=>
        Cross(b-a,p-a)>=-1e-6f&&Cross(c-b,p-b)>=-1e-6f&&Cross(a-c,p-c)>=-1e-6f;
    private static void Triangle(List<SolidVertex> v,Vector2 a,Vector2 b,Vector2 c,float x=1,float y=1,float z=1)
    {v.Add(new(a,x));v.Add(new(b,y));v.Add(new(c,z));}
    private static void Quad(List<SolidVertex> v,Vector2 a,Vector2 b,Vector2 c,Vector2 d,float x=1,float y=1,float z=1,float w=1)
    {Triangle(v,a,b,c,x,y,z);Triangle(v,a,c,d,x,z,w);}
}
