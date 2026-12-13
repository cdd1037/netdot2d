namespace Godot;

/// <summary>A solid polyline. Geometry is retained until a drawing property changes.</summary>
public class Line2D : Node2D
{
    private Vector2[] _points=[];
    private float _width=10;
    private Color _color=Colors.White;
    private bool _closed,_antialiased;
    public Vector2[] Points
    {
        get=>(Vector2[])_points.Clone();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ShapeNodes.Validate(value,_closed?4095:4096);
            if(_points.AsSpan().SequenceEqual(value))return;
            _points=(Vector2[])value.Clone();QueueRedraw();
        }
    }
    public float Width
    {
        get=>_width;
        set
        {
            if(!float.IsFinite(value)||value<0)throw new ArgumentOutOfRangeException(nameof(value));
            if(_width!=value){_width=value;QueueRedraw();}
        }
    }
    public Color DefaultColor {get=>_color;set{if(_color!=value){_color=value;QueueRedraw();}}}
    public bool Antialiased {get=>_antialiased;set{if(_antialiased!=value){_antialiased=value;QueueRedraw();}}}
    public bool Closed
    {
        get=>_closed;
        set
        {
            if(value)ShapeNodes.Validate(_points,4095);
            if(_closed!=value){_closed=value;QueueRedraw();}
        }
    }
    public int GetPointCount()=>_points.Length;
    public Vector2 GetPointPosition(int index)=>_points[index];
    public void SetPointPosition(int index,Vector2 point)
    {
        ShapeNodes.Validate(point);
        if(_points[index]!=point){_points[index]=point;QueueRedraw();}
    }
    public void AddPoint(Vector2 point,int index=-1)
    {
        ShapeNodes.Validate(point);
        if(index==-1)index=_points.Length;
        if((uint)index>(uint)_points.Length||_points.Length>=(_closed?4095:4096))
            throw new ArgumentOutOfRangeException(nameof(index));
        var revised=new Vector2[_points.Length+1];
        _points.AsSpan(0,index).CopyTo(revised);
        revised[index]=point;
        _points.AsSpan(index).CopyTo(revised.AsSpan(index+1));
        _points=revised;QueueRedraw();
    }
    public void RemovePoint(int index)
    {
        if((uint)index>=(uint)_points.Length)throw new ArgumentOutOfRangeException(nameof(index));
        var revised=new Vector2[_points.Length-1];
        _points.AsSpan(0,index).CopyTo(revised);
        _points.AsSpan(index+1).CopyTo(revised.AsSpan(index));
        _points=revised;QueueRedraw();
    }
    public void ClearPoints(){if(_points.Length>0){_points=[];QueueRedraw();}}
    public override void _Draw()
    {
        if(_points.Length<2||Width==0)return;
        DrawPolyline(Closed&&_points.Length>=3&&_points[^1]!=_points[0]? [.._points,_points[0]]:_points,DefaultColor,Width,Antialiased);
    }
}

/// <summary>A single solid, simple polygon (convex or concave).</summary>
public class Polygon2D : Node2D
{
    private Vector2[] _polygon=[];
    private Vector2 _offset;
    private Color _color=Colors.White;
    public Vector2[] Polygon
    {
        get=>(Vector2[])_polygon.Clone();
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ShapeNodes.Validate(value,4096);
            if(_polygon.AsSpan().SequenceEqual(value))return;
            _polygon=(Vector2[])value.Clone();QueueRedraw();
        }
    }
    public Color Color {get=>_color;set{if(_color!=value){_color=value;QueueRedraw();}}}
    public Vector2 Offset {get=>_offset;set{ShapeNodes.Validate(value);if(_offset!=value){_offset=value;QueueRedraw();}}}
    public override void _Draw()
    {
        if(_polygon.Length>=3)DrawColoredPolygon(Offset==Vector2.Zero?_polygon:Array.ConvertAll(_polygon,point=>point+Offset),Color);
    }
}

internal static class ShapeNodes
{
    internal static void Validate(Vector2 point)
    {
        if(!float.IsFinite(point.X)||!float.IsFinite(point.Y))throw new ArgumentOutOfRangeException(nameof(point));
    }
    internal static void Validate(Vector2[] points,int limit)
    {
        if(points.Length>limit)throw new ArgumentOutOfRangeException(nameof(points));
        foreach(var point in points)Validate(point);
    }
}
