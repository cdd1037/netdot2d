namespace Godot;

public readonly record struct Transform2D(Vector2 X, Vector2 Y, Vector2 Origin)
{
    public static Transform2D Identity => new(new(1,0),new(0,1),default);
    public Transform2D(float rotation,Vector2 scale,float skew,Vector2 position) : this(
        Direction(rotation)*scale.X,Perpendicular(rotation+skew)*scale.Y,position) {}
    public Transform2D(float rotation,Vector2 position) : this(rotation,Vector2.One,0,position) {}
    private static Vector2 Direction(float angle)=>new(MathF.Cos(angle),MathF.Sin(angle));
    private static Vector2 Perpendicular(float angle)=>new(-MathF.Sin(angle),MathF.Cos(angle));
    public Vector2 Scale=>new(X.Length(),Y.Length()*(Determinant()<0?-1:1));
    public static Rect2 operator *(Transform2D t,Rect2 r)
    {
        var start=t*r.Position;
        return new Rect2(start,Vector2.Zero).Expand(t*new Vector2(r.End.X,r.Position.Y))
            .Expand(t*new Vector2(r.Position.X,r.End.Y)).Expand(t*r.End);
    }
    public float Determinant()=>X.X*Y.Y-X.Y*Y.X;
    public Vector2 BasisXform(Vector2 v)=>X*v.X+Y*v.Y;
    public static Vector2 operator *(Transform2D a,Vector2 point)=>a.BasisXform(point)+a.Origin;
    public static Transform2D operator *(Transform2D a,Transform2D b)=>
        new(a.BasisXform(b.X),a.BasisXform(b.Y),a*b.Origin);
    public Transform2D AffineInverse()
    {
        float inv=1/Determinant();
        var basis=new Transform2D(new(Y.Y*inv,-X.Y*inv),new(-Y.X*inv,X.X*inv),default);
        return basis with {Origin=basis.BasisXform(Origin)*-1};
    }
}

public class Node2D : CanvasItem
{
    public Vector2 Position {get;set;}
    public float Rotation {get;set;}
    public float RotationDegrees {get=>Rotation*(180/MathF.PI);set=>Rotation=value*(MathF.PI/180);}
    private Vector2 _scale=Vector2.One;
    public Vector2 Scale
    {
        get=>_scale;
        set=>_scale=new(Nonzero(value.X),Nonzero(value.Y));
    }
    public float Skew {get;set;}
    private static float Nonzero(float x)=>MathF.Abs(x)<0.00001f?(x<0?-0.00001f:0.00001f):x;
    public Transform2D Transform
    {
        get=>new(Rotation,Scale,Skew,Position);
        set
        {
            var x=value.X;var y=value.Y;
            float sign=value.Determinant()<0?-1:1;
            Rotation=MathF.Atan2(x.Y,x.X);
            Scale=new(MathF.Sqrt(x.X*x.X+x.Y*x.Y),sign*MathF.Sqrt(y.X*y.X+y.Y*y.Y));
            Skew=MathF.Atan2(sign*(x.X*y.Y-x.Y*y.X),sign*(x.X*y.X+x.Y*y.Y))-MathF.PI/2;
            Position=value.Origin;
        }
    }
    protected override Transform2D LocalCanvasTransform=>Transform;
    public Transform2D GlobalTransform
    {
        get=>GetGlobalTransform();
        set=>Transform=ParentCanvasItemTransform.AffineInverse()*value;
    }
    public Vector2 GlobalPosition
    {
        get=>GetGlobalTransform().Origin;
        set=>Position=ParentCanvasItemTransform.AffineInverse()*value;
    }
    public float GlobalRotation
    {
        get {var x=GlobalTransform.X;return MathF.Atan2(x.Y,x.X);}
    }
    public Vector2 ToGlobal(Vector2 point)=>GlobalTransform*point;
    public Vector2 ToLocal(Vector2 point)=>GlobalTransform.AffineInverse()*point;

}

public class Camera2D : Node2D
{
    public enum AnchorModeEnum { FixedTopLeft,DragCenter }
    public AnchorModeEnum AnchorMode {get;set;}=AnchorModeEnum.DragCenter;
    public enum Camera2DProcessCallback { Physics,Idle }
    private Camera2DProcessCallback _processCallback=Camera2DProcessCallback.Idle;
    public Camera2DProcessCallback ProcessCallback
    {get=>_processCallback;set{if(_processCallback!=value){_processCallback=value;RefreshFrameUpdates();}}}
    public bool LimitEnabled {get;set;}=true;
    public int LimitLeft {get;set;}=-10_000_000;
    public int LimitTop {get;set;}=-10_000_000;
    public int LimitRight {get;set;}=10_000_000;
    public int LimitBottom {get;set;}=10_000_000;
    public bool LimitSmoothed {get;set;}
    public float PositionSmoothingSpeed {get;set;}=5;
    private bool _smoothing;
    private Vector2 _smoothed;
    public bool PositionSmoothingEnabled
    {
        get=>_smoothing;
        set
        {
            if(_smoothing==value)return;
            _smoothing=value;
            ResetSmoothing();RefreshFrameUpdates();
        }
    }
    public void SetLimit(Side side,int value)
    {
        switch(side)
        {
            case Side.Left: LimitLeft=value;break;
            case Side.Top: LimitTop=value;break;
            case Side.Right: LimitRight=value;break;
            case Side.Bottom: LimitBottom=value;break;
            default: throw new ArgumentOutOfRangeException(nameof(side));
        }
    }
    public int GetLimit(Side side)=>side switch
    {
        Side.Left=>LimitLeft,Side.Top=>LimitTop,Side.Right=>LimitRight,Side.Bottom=>LimitBottom,
        _=>throw new ArgumentOutOfRangeException(nameof(side))
    };
    public Vector2 Offset {get;set;}
    public bool IgnoreRotation {get;set;}=true;
    private Vector2 _zoom=Vector2.One;
    public Vector2 Zoom
    {
        get=>_zoom;
        set
        {
            if(!float.IsFinite(value.X)||!float.IsFinite(value.Y)||MathF.Abs(value.X)<0.00001f||MathF.Abs(value.Y)<0.00001f)
                throw new ArgumentException("Camera2D.Zoom must be finite and nonzero");
            _zoom=value;
        }
    }
    private bool _enabled=true;
    public bool Enabled {get=>_enabled;set{if(_enabled==value)return;_enabled=value;GetViewport()?.SelectCamera();}}
    public bool IsCurrent()=>GetViewport()?.Camera==this;
    public void MakeCurrent()=>GetViewport()?.MakeCurrent(this);
    public Vector2 GetTargetPosition()=>Target(GetViewport()?.GetVisibleRect().Size??default);
    public void ResetSmoothing()=>_smoothed=GetTargetPosition();
    internal override FrameWork InternalFrameWork=>!_smoothing||!IsCurrent()?FrameWork.None:
        ProcessCallback==Camera2DProcessCallback.Physics?FrameWork.FixedInternal:FrameWork.IdleInternal;
    internal override void UpdateInternalFrame(double delta,double rawDelta,bool physics)=>Advance(delta,physics);
    internal void Advance(double delta,bool physics)
    {
        if(!_smoothing||!IsCurrent()||physics!=(ProcessCallback==Camera2DProcessCallback.Physics))return;
        _smoothed+=(GetTargetPosition()-_smoothed)*(float)(PositionSmoothingSpeed*delta);
    }
    private Vector2 Target(Vector2 size)
    {
        var target=GlobalPosition;
        if(!LimitEnabled||!LimitSmoothed)return target;
        var span=new Vector2(size.X/Zoom.X,size.Y/Zoom.Y);
        var anchor=AnchorMode==AnchorModeEnum.DragCenter?span*0.5f:default;
        return ClampOrigin(target-anchor,span)+anchor;
    }
    private Vector2 ClampOrigin(Vector2 origin,Vector2 span)=>new(
        ClampAxis(origin.X,span.X,LimitLeft,LimitRight),
        ClampAxis(origin.Y,span.Y,LimitTop,LimitBottom));
    private static float ClampAxis(float origin,float span,int min,int max)
    {
        float end=max-span;
        return end<min?(min+end)*0.5f:Math.Clamp(origin,min,end);
    }
    public Vector2 GetScreenCenterPosition()=>
        GetViewport() is {} view?ScreenToWorld(view.GetVisibleRect().Size)*(view.GetVisibleRect().Size*0.5f):default;
    // Transforms are evaluated on access; only the selected frame callback advances smoothing.
    public void ForceUpdateScroll(){}
    internal Transform2D View(Vector2 size)=>ScreenToWorld(size).AffineInverse();
    private Transform2D ScreenToWorld(Vector2 size)
    {
        var map=new Transform2D(IgnoreRotation?0:GlobalRotation,new(1/Zoom.X,1/Zoom.Y),0,default);
        var anchor=AnchorMode==AnchorModeEnum.DragCenter?map.BasisXform(size*0.5f):default;
        var origin=(_smoothing?_smoothed:Target(size))-anchor;
        if(LimitEnabled&&(!_smoothing||!LimitSmoothed))
            origin=ClampOrigin(origin,anchor*2);
        return map with {Origin=origin+Offset};
    }
}
