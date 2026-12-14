namespace Godot;

internal sealed class SignalWaiters
{
    private List<TaskCompletionSource>? _pending;
    internal Task Wait(bool active)
    {
        var wait=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if(active)(_pending??=[]).Add(wait);
        return wait.Task;
    }
    // An interrupted signal source never emits its success signal. Drop the
    // subscriptions without resuming game code that is awaiting that signal.
    internal void Clear()=>_pending=null;
    internal void Emit()
    {
        var ready=_pending;_pending=null;
        if(ready is not null)foreach(var wait in ready)wait.TrySetResult();
    }
}
public sealed class SceneTreeTimer:GodotObject
{
    public static class SignalName {public const string Timeout="timeout";}
    private SignalWaiters? _waiters;
    private bool _finished;
    internal Task WaitTimeout()=>(_waiters??=new()).Wait(!_finished);
    internal void Discard(){_finished=true;_waiters?.Clear();}
    internal SceneTreeTimer(double time,bool physics,bool processAlways,bool ignoreTimeScale)
    {TimeLeft=time;Physics=physics;ProcessAlways=processAlways;IgnoreTimeScale=ignoreTimeScale;}
    internal bool IgnoreTimeScale {get;}
    internal bool ProcessAlways {get;}
    internal bool Physics {get;}
    public double TimeLeft {get;set;}
    public event Action? Timeout;
    internal bool Advance(double delta)
    {
        TimeLeft-=delta;
        if(TimeLeft>0)return true;
        _finished=true;try{Timeout?.Invoke();}finally{_waiters?.Emit();}return false;
    }
}

public sealed class Tween:GodotObject
{
    public static class SignalName {public const string Finished="finished";}
    private SignalWaiters? _waiters;
    internal Task WaitFinished()=>(_waiters??=new()).Wait(!_done);
    public enum TweenProcessMode { Physics,Idle }
    public enum TransitionType { Linear,Sine,Quint,Quart,Quad,Expo,Elastic,Cubic,Circ,Bounce,Back,Spring }
    public enum EaseType { In,Out,InOut,OutIn }
    private readonly List<List<Tweener>> _groups=[];
    private Node? _bound;
    private int _index,_completed,_loops=1;
    private long _runRevision;
    private double _speed=1;
    private bool _started,_done,_running=true,_defaultParallel,_nextParallel;
    internal TweenProcessMode ProcessMode=TweenProcessMode.Idle;
    private TransitionType _transition=TransitionType.Linear;
    private EaseType _ease=EaseType.InOut;
    public event Action? Finished;
    public event Action<long>? StepFinished,LoopFinished;

    public Tween BindNode(Node node){_bound=node;return this;}
    public Tween SetProcessMode(TweenProcessMode mode){ProcessMode=mode;return this;}
    public Tween SetSpeedScale(double speed)
    {if(!double.IsFinite(speed)||speed<0)throw new ArgumentOutOfRangeException(nameof(speed));_speed=speed;return this;}
    public Tween SetLoops(int loops=0){if(loops<0)throw new ArgumentOutOfRangeException(nameof(loops));_loops=loops;return this;}
    public Tween SetParallel(bool parallel=true){_defaultParallel=_nextParallel=parallel;return this;}
    public Tween Parallel(){_nextParallel=true;return this;}
    public Tween Chain(){_nextParallel=false;return this;}
    public Tween SetTrans(TransitionType type){PropertyTweener.Validate(type);_transition=type;return this;}
    public Tween SetEase(EaseType ease){_ease=ease;return this;}
    public bool IsValid()=>!_done;
    public bool IsRunning()=>!_done&&_running;
    public void Pause()=>_running=false;
    public void Play(){if(!_done)_running=true;}
    public void Stop(){if(!_done){_runRevision++;Reset();_running=false;_started=false;_completed=0;}}
    public void Kill(){_done=true;_running=false;_waiters?.Clear();}
    private void Complete(){_done=true;_running=false;try{Finished?.Invoke();}finally{_waiters?.Emit();}}
    public PropertyTweener TweenProperty(Node target,string property,object finalVal,double duration)=>
        Add(new PropertyTweener(target,property,finalVal,duration,_transition,_ease));
    public MethodTweener TweenMethod(Callable method,Variant from,Variant to,double duration)=>
        Add(new MethodTweener(method,from,to,duration,_transition,_ease));
    public CallbackTweener TweenCallback(Callable callback)=>Add(new CallbackTweener(callback));
    public IntervalTweener TweenInterval(double time)=>Add(new IntervalTweener(time));
    private T Add<T>(T tweener) where T:Tweener
    {
        if(_started||_done)throw new InvalidOperationException("Cannot add to a started or invalid Tween");
        if(_groups.Count==0||!_nextParallel)_groups.Add([]);
        _groups[^1].Add(tweener);_nextParallel=_defaultParallel;
        return tweener;
    }
    private void Reset()
    {
        _index=0;
        foreach(var group in _groups)foreach(var step in group)step.Reset();
    }
    internal bool Advance(double delta,SceneTree tree)
    {
        if(_bound?.IsFreed==true)Kill();
        if(_done)return false;
        if(!_running||_bound is not null&&(_bound.GetTree()!=tree||!_bound.CanProcess())||_bound is null&&tree.Paused)return true;
        if(_groups.Count==0){Kill();return false;}
        long revision=_runRevision;
        _started=true;delta*=_speed;
        for(int guard=0;!_done&&_running&&guard<1024;guard++)
        {
            double left=delta;
            bool waiting=false;
            foreach(var step in _groups[_index])
            {
                var result=step.Advance(delta);
                if(revision!=_runRevision||_done||!_running)return !_done;
                if(result is {} remaining)left=Math.Min(left,remaining);
                else waiting=true;
            }
            if(waiting)return true;
            StepFinished?.Invoke(_index);
            if(revision!=_runRevision||_done)return !_done;
            _index++;
            if(_index==_groups.Count)
            {
                _completed++;
                if(_loops!=0&&_completed>=_loops){Complete();return false;}
                Reset();LoopFinished?.Invoke(_completed);
                if(revision!=_runRevision||_done)return !_done;
                if(left>=delta&&_loops==0){Kill();return false;} // Endless zero-duration sequence.
            }
            delta=left;
        }
        return !_done;
    }
}
public abstract class Tweener
{
    private double _elapsed;
    private long _resetRevision;
    private bool _started,_finished;
    protected double Delay,Duration;
    protected Tweener(double duration)=>Duration=ValidateTime(duration);
    protected static double ValidateTime(double time)=>
        double.IsFinite(time)&&time>=0?time:throw new ArgumentOutOfRangeException(nameof(time));
    protected virtual void Begin(){}
    protected virtual void Apply(double progress){}
    protected virtual void Complete(){}
    internal void Reset(){_resetRevision++;_elapsed=0;_started=_finished=false;}
    internal double? Advance(double delta)
    {
        if(_finished)return delta;
        long revision=_resetRevision;
        _elapsed+=delta;
        if(_elapsed<Delay)return null;
        if(!_started){_started=true;Begin();}
        if(revision!=_resetRevision)return null;
        double active=_elapsed-Delay;
        bool finished=active+1e-12>=Duration;
        Apply(finished?1:Math.Max(0,active/Duration));
        if(revision!=_resetRevision||!finished)return null;
        _finished=true;Complete();
        return Math.Max(0,active-Duration);
    }
}
public sealed class CallbackTweener : Tweener
{
    private readonly Callable _call;
    internal CallbackTweener(Callable call):base(0)=>_call=call;
    public CallbackTweener SetDelay(double delay){Delay=ValidateTime(delay);return this;}
    protected override void Complete()=>_call.Handler();
}
public sealed class IntervalTweener : Tweener
{
    internal IntervalTweener(double duration):base(duration){}
}
public sealed class MethodTweener : Tweener
{
    private readonly Action<Variant> _call;
    private readonly Func<double,Variant> _blend;
    private Tween.TransitionType _transition;
    private Tween.EaseType _ease;
    internal MethodTweener(Callable method,Variant from,Variant to,double duration,Tween.TransitionType transition,Tween.EaseType ease):base(duration)
    {
        _call=method.OneArgument??throw new ArgumentException("TweenMethod requires one-argument Callable",nameof(method));
        _blend=Interpolate(from,to);_transition=transition;_ease=ease;
    }
    public MethodTweener SetDelay(double delay){Delay=ValidateTime(delay);return this;}
    public MethodTweener SetTrans(Tween.TransitionType trans){PropertyTweener.Validate(trans);_transition=trans;return this;}
    public MethodTweener SetEase(Tween.EaseType ease){_ease=ease;return this;}
    protected override void Apply(double progress)=>_call(_blend(PropertyTweener.Ease(progress,_transition,_ease)));
    private static Func<double,Variant> Interpolate(Variant from,Variant to)
    {
        if(from.VariantType is Variant.Type.Int or Variant.Type.Float&&to.VariantType is Variant.Type.Int or Variant.Type.Float)
        {
            double a=from.AsDouble(),b=to.AsDouble();
            if(!double.IsFinite(a)||!double.IsFinite(b))throw new ArgumentException("TweenMethod endpoints must be finite");
            if(from.VariantType==Variant.Type.Int&&to.VariantType==Variant.Type.Int)
                return t=>t==0?from:t==1?to:(Variant)(long)Math.Round(a+(b-a)*t,MidpointRounding.AwayFromZero);
            return t=>t==0?from:t==1?to:(Variant)(a+(b-a)*t);
        }
        if(from.VariantType==Variant.Type.Vector2&&to.VariantType==Variant.Type.Vector2)
        {
            var a=from.AsVector2();var b=to.AsVector2();
            return t=>t==0?from:t==1?to:(Variant)(a+(b-a)*(float)t);
        }
        if(from.VariantType==Variant.Type.Color&&to.VariantType==Variant.Type.Color)
        {
            var a=from.AsColor();var b=to.AsColor();
            return t=>t==0?from:t==1?to:(Variant)new Color(
                Mathf.Lerp(a.R,b.R,(float)t),Mathf.Lerp(a.G,b.G,(float)t),
                Mathf.Lerp(a.B,b.B,(float)t),Mathf.Lerp(a.A,b.A,(float)t));
        }
        throw new NotSupportedException($"TweenMethod endpoints {from.VariantType}/{to.VariantType}");
    }
}
public sealed class PropertyTweener : Tweener
{
    private readonly Node _node;
    private readonly Func<object> _get;
    private readonly Action<object> _set;
    private readonly object _destination,_original;
    private object? _from,_start,_end;
    private bool _relative;
    private Tween.TransitionType _transition;
    private Tween.EaseType _ease;
    internal PropertyTweener(Node target,string path,object final,double duration,Tween.TransitionType trans,Tween.EaseType ease):base(duration)
    {
        _node=target;(_get,_set)=Access(target,path);
        _original=_get();_destination=ConvertTo(final,_original);_transition=trans;_ease=ease;
    }
    public PropertyTweener SetDelay(double delay){Delay=ValidateTime(delay);return this;}
    public PropertyTweener SetTrans(Tween.TransitionType trans){Validate(trans);_transition=trans;return this;}
    public PropertyTweener SetEase(Tween.EaseType ease){_ease=ease;return this;}
    public PropertyTweener AsRelative(){_relative=true;return this;}
    public PropertyTweener From(object value){_from=ConvertTo(value,_original);return this;}
    public PropertyTweener FromCurrent(){_from=_get();return this;}
    protected override void Begin()
    {
        _start=_from??_get();
        _end=_relative?Add(_start,_destination):_destination;
    }
    protected override void Apply(double progress)
    {
        if(_node.IsFreed)return;
        double p=Ease(progress,_transition,_ease);
        _set(progress>=1?_end!:Blend(_start!,_end!,p));
    }
    internal static void Validate(Tween.TransitionType trans)
    {
        if(trans is not (Tween.TransitionType.Linear or Tween.TransitionType.Sine or Tween.TransitionType.Quad or Tween.TransitionType.Cubic or Tween.TransitionType.Expo or Tween.TransitionType.Elastic))
            throw new NotSupportedException($"Tween transition {trans}");
    }
    internal static double Ease(double t,Tween.TransitionType trans,Tween.EaseType ease)
    {
        if(t<=0||t>=1)return t<=0?0:1;
        double In(double p)=>trans switch
        {
            Tween.TransitionType.Sine=>1-Math.Cos(p*Math.PI/2),
            Tween.TransitionType.Quad=>p*p,
            Tween.TransitionType.Cubic=>p*p*p,
            Tween.TransitionType.Expo=>p==0?0:Math.Pow(2,10*(p-1))-.001,
            Tween.TransitionType.Elastic=>p is 0 or 1?p:Math.Pow(2,10*(p-1))*Math.Cos(Math.Tau*(p-1)/.3),
            _=>p
        };
        double Out(double p)=>trans switch
        {
            Tween.TransitionType.Expo=>p==1?1:1.001*(1-Math.Pow(2,-10*p)),
            Tween.TransitionType.Elastic=>p is 0 or 1?p:1-Math.Pow(2,-10*p)*Math.Cos(Math.Tau*p/.3),
            _=>1-In(1-p)
        };
        if(ease==Tween.EaseType.InOut)
        {
            double h=2*t-1;
            if(trans==Tween.TransitionType.Expo)
                return h<0?.5*Math.Pow(2,10*h)-.0005:.50025*(2-Math.Pow(2,-10*h));
            if(trans==Tween.TransitionType.Elastic)
                return h<0?.5*Math.Pow(2,10*h)*Math.Cos(Math.Tau*h/.45):1-.5*Math.Pow(2,-10*h)*Math.Cos(Math.Tau*h/.45);
        }
        return ease switch
        {
            Tween.EaseType.In=>In(t),
            Tween.EaseType.Out=>Out(t),
            Tween.EaseType.InOut=>t<.5?In(t*2)/2:.5+Out(t*2-1)/2,
            Tween.EaseType.OutIn=>t<.5?Out(t*2)/2:.5+In(t*2-1)/2,
            _=>t
        };
    }
    private static object ConvertTo(object value,object format)=>format switch
    {
        float=>Convert.ToSingle(value),double=>Convert.ToDouble(value),
        Vector2 when value is Vector2=>value,
        _=>throw new ArgumentException("Tween property type mismatch")
    };
    private static object Add(object a,object b)=>a switch
    {
        float x=>x+(float)b,double x=>x+(double)b,Vector2 v=>v+(Vector2)b,_=>throw new ArgumentException()
    };
    private static object Blend(object a,object b,double t)=>a switch
    {
        float x=>(float)(x+((float)b-x)*t),
        double x=>x+((double)b-x)*t,
        Vector2 v=>v+((Vector2)b-v)*(float)t,
        _=>throw new ArgumentException()
    };
    internal static (Func<object>,Action<object>) Access(Node node,string path)
    {
        var parts=path.Split(':');
        if(parts.Length is <1 or >2)throw new NotSupportedException($"Tween property {path}");
        (Func<object> Get,Action<object> Set) access;
        if(node is Node2D n)
        {
            access=parts[0] switch
            {
                "position"=>(()=>n.Position,value=>n.Position=(Vector2)value),
                "global_position"=>(()=>n.GlobalPosition,value=>n.GlobalPosition=(Vector2)value),
                "scale"=>(()=>n.Scale,value=>n.Scale=(Vector2)value),
                "rotation"=>(()=>n.Rotation,value=>n.Rotation=(float)value),
                "rotation_degrees"=>(()=>n.RotationDegrees,value=>n.RotationDegrees=(float)value),
                "skew"=>(()=>n.Skew,value=>n.Skew=(float)value),
                "progress" when n is PathFollow2D f=>(()=>f.Progress,value=>f.Progress=(float)value),
                "progress_ratio" when n is PathFollow2D f=>(()=>f.ProgressRatio,value=>f.ProgressRatio=(float)value),
                "h_offset" when n is PathFollow2D f=>(()=>f.HOffset,value=>f.HOffset=(float)value),
                "v_offset" when n is PathFollow2D f=>(()=>f.VOffset,value=>f.VOffset=(float)value),
                _=>throw new NotSupportedException($"Tween property {path}")
            };
        }
        else if(node is Control control)
        {
            access=parts[0] switch
            {
                "position"=>(()=>control.Position,v=>control.Position=(Vector2)v),
                "size"=>(()=>control.Size,v=>control.Size=(Vector2)v),
                "scale"=>(()=>control.Scale,v=>control.Scale=(Vector2)v),
                "pivot_offset"=>(()=>control.PivotOffset,v=>control.PivotOffset=(Vector2)v),
                "rotation"=>(()=>control.Rotation,v=>control.Rotation=(float)v),
                _=>throw new NotSupportedException($"Tween property {path}")
            };
        }
        else throw new NotSupportedException($"Tween property {node.GetType().Name}.{path}");
        if(parts.Length==1)return access;
        var (get,set)=access;
        if(get() is Vector2&&(parts[1] is "x" or "y"))
        {
            bool x=parts[1]=="x";
            float Read(){var v=(Vector2)get();return x?v.X:v.Y;}
            void Write(object value){var v=(Vector2)get();set(x?new Vector2((float)value,v.Y):new Vector2(v.X,(float)value));}
            return (()=>Read(),Write);
        }
        throw new NotSupportedException($"Tween property {node.GetType().Name}.{path}");
    }
}
