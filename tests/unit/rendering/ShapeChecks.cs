using Godot;

internal static partial class UnitChecks
{
    private static void RetainedShapeNodes()
    {
        Vector2[] points=[new(0,0),new(40,0),new(40,20),new(20,10),new(0,20)];
        var polygon=new Polygon2D{Polygon=points};
        var line=new Line2D{Points=points,Width=4,Closed=true};
        points[0]=new(999,999);
        var polygonGeometry=polygon.DrawList()[0].Geometry;
        var lineGeometry=line.DrawList()[0].Geometry;
        Check(polygon.Polygon[0]==Vector2.Zero&&line.GetPointPosition(0)==Vector2.Zero,"public point arrays are copied");
        Check(polygonGeometry is {Length:9}&&lineGeometry is {Length:30},"concave ear clipping and closed line");
        polygon.Position=new(3,4);
        line.Position=new(7,3);
        Check(ReferenceEquals(polygon.DrawList()[0].Geometry,polygonGeometry)&&
            ReferenceEquals(line.DrawList()[0].Geometry,lineGeometry),"translation retains both meshes");
        line.SetPointPosition(1,new(45,0));polygon.Offset=new(4,0);
        Check(!ReferenceEquals(polygon.DrawList()[0].Geometry,polygonGeometry)&&
            !ReferenceEquals(line.DrawList()[0].Geometry,lineGeometry),"drawing properties invalidate cached meshes");
        line.ClearPoints();Check(line.DrawList().Count==0,"empty line removes cached draw");
        polygon.Free();line.Free();
        Console.WriteLine("PASS authored shape geometry invalidation and retention");
    }
}
