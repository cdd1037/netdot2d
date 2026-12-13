namespace Godot;

public sealed class Curve2D : Resource
{
    private readonly record struct Point(Vector2 Position,Vector2 In,Vector2 Out);
    private readonly record struct Baked(Vector2 Position,Vector2 Tangent,float Distance);
    private readonly List<Point> _points=[];
    private Baked[]? _baked;
    private float _interval=5;

    public event Action? Changed;
    public int PointCount
    {
        get=>_points.Count;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            if(value==_points.Count)return;
            if(value<_points.Count)_points.RemoveRange(value,_points.Count-value);
            else while(_points.Count<value)_points.Add(default);
            Invalidate();
        }
    }
    public float BakeInterval
    {
        get=>_interval;
        set
        {
            if(!float.IsFinite(value)||value<=0)throw new ArgumentOutOfRangeException(nameof(value));
            if(_interval==value)return;
            _interval=value;Invalidate();
        }
    }
    public void AddPoint(Vector2 position,Vector2 @in=default,Vector2 @out=default,int index=-1)
    {
        _points.Insert(index<0||index>_points.Count?_points.Count:index,new(position,@in,@out));
        Invalidate();
    }
    public void RemovePoint(int index){_points.RemoveAt(index);Invalidate();}
    public void ClearPoints(){if(_points.Count==0)return;_points.Clear();Invalidate();}
    public Vector2 GetPointPosition(int index)=>_points[index].Position;
    public Vector2 GetPointIn(int index)=>_points[index].In;
    public Vector2 GetPointOut(int index)=>_points[index].Out;
    public void SetPointPosition(int index,Vector2 position){_points[index]=_points[index] with {Position=position};Invalidate();}
    public void SetPointIn(int index,Vector2 position){_points[index]=_points[index] with {In=position};Invalidate();}
    public void SetPointOut(int index,Vector2 position){_points[index]=_points[index] with {Out=position};Invalidate();}
    private void Invalidate(){_baked=null;Changed?.Invoke();}

    private readonly record struct Bezier(Vector2 A,Vector2 B,Vector2 C,Vector2 D)
    {
        public Vector2 At(float t)
        {
            var u=1-t;
            return u*u*u*A+3*u*u*t*B+3*u*t*t*C+t*t*t*D;
        }
        public Vector2 Tangent(float t)
        {
            var u=1-t;
            var v=t==0&&A==B?(C==A?D-A:C-A):
                t==1&&C==D?(B==D?D-A:D-B):
                B==D&&C==A?D-A:u*u*(B-A)+2*u*t*(C-B)+t*t*(D-C);
            float length=v.Length();
            return length>0?v/length:Vector2.Zero;
        }
    }
    private Bezier Segment(int i)
    {
        var a=_points[i];var b=_points[i+1];
        return new(a.Position,a.Position+a.Out,b.Position+b.In,b.Position);
    }
    public Vector2 Sample(int index,float t)=>
        _points.Count==0?Vector2.Zero:index<0?_points[0].Position:
        index>=_points.Count-1?_points[^1].Position:Segment(index).At(t);
    public Vector2 SampleF(float index)
    {
        if(!float.IsFinite(index))return default;
        index=Math.Clamp(index,0,_points.Count);
        return Sample((int)index,index%1);
    }

    private Baked[] Bake()
    {
        if(_baked is {} cached)return cached;
        if(_points.Count==0)return _baked=[];
        if(_points.Count==1)return _baked=[new(_points[0].Position,Vector2.Right,0)];
        var output=new List<Baked>{new(_points[0].Position,Segment(0).Tangent(0),0)};
        float intervalSquared=_interval*_interval;
        for(int i=0;i<_points.Count-1;i++)
        {
            var segment=Segment(i);
            Subdivide(segment,0,1,segment.A,segment.D,0);
            Append(segment.D,segment.Tangent(1));
        }
        return _baked=output.ToArray();

        void Subdivide(Bezier s,float start,float end,Vector2 a,Vector2 b,int depth)
        {
            if(depth>=10||a.DistanceSquaredTo(b)<=intervalSquared)return;
            float t=(start+end)*.5f;
            var point=s.At(t);
            Subdivide(s,start,t,a,point,depth+1);
            Append(point,s.Tangent(t));
            Subdivide(s,t,end,point,b,depth+1);
        }
        void Append(Vector2 pos,Vector2 tangent)
        {
            var prev=output[^1];
            float distance=prev.Position.DistanceTo(pos);
            if(distance>0)output.Add(new(pos,tangent,prev.Distance+distance));
        }
    }

    public float GetBakedLength()=>Bake() is {Length:>0} p?p[^1].Distance:0;
    public Vector2[] GetBakedPoints()=>Array.ConvertAll(Bake(),x=>x.Position);
    public Vector2 SampleBaked(float offset=0,bool cubic=false)=>SamplePose(offset,cubic,false).Position;
    internal (Vector2 Position,float Angle) SamplePose(float offset,bool cubic,bool rotate)
    {
        var p=Bake();
        if(p.Length==0||!float.IsFinite(offset))return default;
        if(p.Length==1)return (p[0].Position,0);
        offset=Math.Clamp(offset,0,p[^1].Distance);
        int lower=0,upper=p.Length-1;
        while(upper-lower>1)
        {
            int mid=lower+(upper-lower)/2;
            if(offset<=p[mid].Distance)upper=mid;else lower=mid;
        }
        var a=p[lower];var b=p[upper];
        float length=b.Distance-a.Distance;
        float t=length>0?(offset-a.Distance)/length:0;
        Vector2 start=a.Position,end=b.Position;
        Vector2 position=start.Lerp(end,t);
        if(cubic)
        {
            var pre=p[Math.Max(0,lower-1)].Position;
            var post=p[Math.Min(p.Length-1,upper+1)].Position;
            float t2=t*t;
            position=.5f*(2*start+(-pre+end)*t+(2*pre-5*start+4*end-post)*t2+
                (-pre+3*start-3*end+post)*(t2*t));
        }
        if(!rotate)return (position,0);
        var d=b.Position-a.Position;
        Vector2 forward=a.Tangent==Vector2.Zero?d:a.Tangent,next=b.Tangent==Vector2.Zero?d:b.Tangent;
        float angle=MathF.Atan2(forward.Y,forward.X);
        float delta=MathF.Atan2(forward.X*next.Y-forward.Y*next.X,forward.X*next.X+forward.Y*next.Y);
        return (position,angle+delta*t);
    }
    public Transform2D SampleBakedWithRotation(float offset=0,bool cubic=false)
    {
        var (position,angle)=SamplePose(offset,cubic,true);
        return new(angle,position);
    }

    public Vector2 GetClosestPoint(Vector2 point)=>Closest(point).Position;
    public float GetClosestOffset(Vector2 point)=>Closest(point).Offset;
    private (Vector2 Position,float Offset) Closest(Vector2 point)
    {
        var baked=Bake();
        if(baked.Length==0)return default;
        var best=baked[0].Position;
        float distance=best.DistanceSquaredTo(point),offset=0;
        for(int i=1;i<baked.Length;i++)
        {
            var a=baked[i-1];var b=baked[i];
            Vector2 d=b.Position-a.Position,v=point-a.Position;
            float n=d.X*d.X+d.Y*d.Y;
            if(n==0)continue;
            float t=Math.Clamp((d.X*v.X+d.Y*v.Y)/n,0,1);
            var projected=a.Position+d*t;
            float sq=projected.DistanceSquaredTo(point);
            if(sq>=distance)continue;
            best=projected;distance=sq;offset=a.Distance+(b.Distance-a.Distance)*t;
        }
        return (best,offset);
    }
}

public class Path2D : Node2D
{
    private Curve2D? _curve;
    public event Action? CurveChanged;
    public Curve2D? Curve
    {
        get=>_curve;
        set
        {
            if(ReferenceEquals(value,_curve))return;
            if(_curve is not null&&IsInsideTree())_curve.Changed-=OnCurveChanged;
            _curve=value;
            if(_curve is not null&&IsInsideTree())_curve.Changed+=OnCurveChanged;
            OnCurveChanged();
        }
    }
    internal override void OnEnteringTree(){if(_curve is not null)_curve.Changed+=OnCurveChanged;}
    internal override void OnLeavingTree(){if(_curve is not null)_curve.Changed-=OnCurveChanged;}
    private void OnCurveChanged()
    {
        if(!IsInsideTree())return;
        CurveChanged?.Invoke();
        foreach(var child in Children)
            if(child is PathFollow2D follower&&follower.IsInsideTree())follower.UpdatePathTransform();
    }
}
public class PathFollow2D : Node2D
{
    private float _progress,_h,_v;
    private bool _rotates=true;
    private Curve2D? Curve=>IsInsideTree()?(Parent as Path2D)?.Curve:null;
    public bool Rotates {get=>_rotates;set{_rotates=value;UpdatePathTransform();}}
    public bool CubicInterp {get;set;}=true;
    public bool Loop {get;set;}=true;
    public float HOffset {get=>_h;set{_h=value;UpdatePathTransform();}}
    public float VOffset {get=>_v;set{_v=value;UpdatePathTransform();}}
    public float Progress
    {
        get=>_progress;
        set
        {
            if(!float.IsFinite(value))throw new ArgumentOutOfRangeException(nameof(value));
            _progress=value;
            if(Curve is {} curve)
            {
                float length=curve.GetBakedLength();
                if(Loop&&length>0)
                {
                    _progress=value%length;
                    if(_progress<0)_progress+=length;
                    if(!Mathf.IsZeroApprox(value)&&Mathf.IsZeroApprox(_progress))_progress=length;
                }
                else _progress=Math.Clamp(value,0,length);
            }
            UpdatePathTransform();
        }
    }
    public float ProgressRatio
    {
        get=>Curve?.GetBakedLength() is >0 and var length?_progress/length:0;
        set{if(Curve?.GetBakedLength() is >0 and var length)Progress=value*length;}
    }

    internal float? AuthoredProgressRatio {get;set;}
    internal override void OnEnteringTree()
    {
        if(AuthoredProgressRatio is {} ratio)
        {
            AuthoredProgressRatio=null;
            ProgressRatio=ratio;
        }
        else UpdatePathTransform();
    }
    internal void UpdatePathTransform()
    {
        if(Curve is not {} curve||curve.GetBakedLength()==0)return;
        var (position,angle)=curve.SamplePose(_progress,CubicInterp,_rotates);
        if(_rotates)
        {
            Rotation=angle;
            var f=new Vector2(MathF.Cos(angle),MathF.Sin(angle));
            position+=f*_h+new Vector2(-f.Y,f.X)*_v;
        }
        else position+=new Vector2(_h,_v);
        Position=position;
    }
}
