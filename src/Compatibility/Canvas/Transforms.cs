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
    public static Rect2 operator *(Transform2D transform, Rect2 rectangle)
    {
        var (min, max) = transform.Bounds(rectangle.Position, rectangle.End);
        return new(min, max - min);
    }

    // Keep both extrema until the caller chooses how to round them.
    // Reconstructing max from min + size can lose a pixel near a scissor edge.
    internal (Vector2 Min, Vector2 Max) Bounds(Vector2 start, Vector2 end)
    {
        var a = this * start;
        var b = this * new Vector2(end.X, start.Y);
        var c = this * new Vector2(start.X, end.Y);
        var d = this * end;
        return (a.Min(b).Min(c.Min(d)), a.Max(b).Max(c.Max(d)));
    }

    internal UiRect UiBounds(Rect2 rectangle)
    {
        var (min, max) = Bounds(rectangle.Position, rectangle.End);
        return new(min.X, min.Y, max.X - min.X, max.Y - min.Y);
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
    internal override Vector2 SortLocalOrigin=>Position;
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
    private float _positionSmoothingSpeed=5,_rotationSmoothingSpeed=5;
    public float PositionSmoothingSpeed
    {get=>_positionSmoothingSpeed;set=>_positionSmoothingSpeed=SmoothingSpeed(value);}
    private bool _smoothing;
    private Vector2 _smoothed,_dragCenter;
    private bool _dragInitialized,_rotationSmoothing;
    private float _smoothedAngle,_dragX,_dragY;
    private bool _dragXChanged,_dragYChanged;
    public bool DragHorizontalEnabled {get;set;}
    public bool DragVerticalEnabled {get;set;}
    public float DragLeftMargin {get;set;}=.2f;
    public float DragTopMargin {get;set;}=.2f;
    public float DragRightMargin {get;set;}=.2f;
    public float DragBottomMargin {get;set;}=.2f;
    public float DragHorizontalOffset {get=>_dragX;set{if(_dragX!=value){_dragX=value;_dragXChanged=true;}}}
    public float DragVerticalOffset {get=>_dragY;set{if(_dragY!=value){_dragY=value;_dragYChanged=true;}}}
    public float GetDragMargin(Side side)=>side switch
    {
        Side.Left=>DragLeftMargin,Side.Top=>DragTopMargin,Side.Right=>DragRightMargin,Side.Bottom=>DragBottomMargin,
        _=>throw new ArgumentOutOfRangeException(nameof(side))
    };
    public void SetDragMargin(Side side,float value)
    {
        switch(side)
        {
            case Side.Left: DragLeftMargin=value;break;
            case Side.Top: DragTopMargin=value;break;
            case Side.Right: DragRightMargin=value;break;
            case Side.Bottom: DragBottomMargin=value;break;
            default: throw new ArgumentOutOfRangeException(nameof(side));
        }
    }
    public float RotationSmoothingSpeed
    {get=>_rotationSmoothingSpeed;set=>_rotationSmoothingSpeed=SmoothingSpeed(value);}
    private static float SmoothingSpeed(float value)=>
        float.IsFinite(value)?Math.Max(0,value):throw new ArgumentOutOfRangeException(nameof(value));
    public bool RotationSmoothingEnabled
    {
        get=>_rotationSmoothing;
        set
        {
            if(_rotationSmoothing==value)return;
            _smoothedAngle=GlobalRotation;_rotationSmoothing=value;RefreshFrameUpdates();
        }
    }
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
    public void ResetSmoothing()
    {
        _smoothed=GetTargetPosition();
        _smoothedAngle=GlobalRotation;
    }
    internal void InitializeCamera()
    {
        _dragInitialized=false;
        _dragCenter=GlobalPosition;
        _smoothed=_dragCenter;
        _smoothedAngle=GlobalRotation;
    }
    public float GetScreenRotation()=>IgnoreRotation?0:_rotationSmoothing?_smoothedAngle:GlobalRotation;
    internal override FrameWork InternalFrameWork=>(!_smoothing&&!_rotationSmoothing)||!IsCurrent()?FrameWork.None:
        ProcessCallback==Camera2DProcessCallback.Physics?FrameWork.FixedInternal:FrameWork.IdleInternal;
    internal override void UpdateInternalFrame(double delta,double rawDelta,bool physics)=>Advance(delta,physics);
    internal void Advance(double delta,bool physics)
    {
        if(!IsCurrent()||physics!=(ProcessCallback==Camera2DProcessCallback.Physics))return;
        if(_smoothing)_smoothed+=(GetTargetPosition()-_smoothed)*(float)(PositionSmoothingSpeed*delta);
        if(_rotationSmoothing&&!IgnoreRotation)
        {
            float difference=(GlobalRotation-_smoothedAngle)%MathF.Tau;
            float shortest=(2*difference)%MathF.Tau-difference;
            _smoothedAngle+=shortest*(float)(RotationSmoothingSpeed*delta);
        }
    }
    private Vector2 Target(Vector2 size)
    {
        var target=GlobalPosition;
        var span=new Vector2(size.X/Zoom.X,size.Y/Zoom.Y);
        if(AnchorMode==AnchorModeEnum.DragCenter&&(DragHorizontalEnabled||DragVerticalEnabled||_dragX!=0||_dragY!=0||_dragXChanged||_dragYChanged))
        {
            if(_dragInitialized)
            {
                target.X=DragAxis(target.X,_dragCenter.X,size.X,span.X,DragLeftMargin,DragRightMargin,_dragX,DragHorizontalEnabled&&!_dragXChanged);
                target.Y=DragAxis(target.Y,_dragCenter.Y,size.Y,span.Y,DragTopMargin,DragBottomMargin,_dragY,DragVerticalEnabled&&!_dragYChanged);
                _dragXChanged=_dragYChanged=false;
            }
            _dragInitialized=true;
        }
        _dragCenter=target;
        if(!LimitEnabled||!LimitSmoothed)return target;
        var anchor=AnchorMode==AnchorModeEnum.DragCenter?span*0.5f:default;
        return ClampOrigin(target-anchor,span)+anchor;
    }
    private static float DragAxis(float target,float old,float size,float span,float before,float after,float offset,bool follow)
    {
        if(follow)return MathF.Max(target-span*.5f*after,MathF.Min(old,target+span*.5f*before));
        return target+size*.5f*(offset<0?after:before)*offset;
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
        var spanScale=new Vector2(1/Zoom.X,1/Zoom.Y);
        float angle=IgnoreRotation?0:GetScreenRotation();
        var basisScale=IgnoreRotation?spanScale:new Vector2(MathF.Abs(spanScale.X),MathF.CopySign(MathF.Abs(spanScale.Y),MathF.Sign(spanScale.X)*MathF.Sign(spanScale.Y)));
        var map=new Transform2D(angle,basisScale,0,default);
        var anchor=AnchorMode==AnchorModeEnum.DragCenter
            ?new Transform2D(angle,Vector2.Zero).BasisXform(new(size.X*spanScale.X*.5f,size.Y*spanScale.Y*.5f)):default;
        var origin=(_smoothing?_smoothed:Target(size))-anchor;
        if(LimitEnabled&&(!_smoothing||!LimitSmoothed))
            origin=ClampOrigin(origin,anchor*2);
        return map with {Origin=origin+Offset};
    }
}
