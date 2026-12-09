namespace Godot;

public class Timer : Node
{
    public enum TimerProcessCallback { Physics,Idle }
    private double _waitTime=1,_left=-1;
    private bool _running;
    public double WaitTime
    {
        get=>_waitTime;
        set
        {
            if(!double.IsFinite(value)||value<=0)throw new ArgumentOutOfRangeException(nameof(value));
            _waitTime=value;
        }
    }
    public double TimeLeft=>Math.Max(0,_left);
    private TimerProcessCallback _processCallback=TimerProcessCallback.Idle;
    public TimerProcessCallback ProcessCallback
    {get=>_processCallback;set{if(_processCallback!=value){_processCallback=value;RefreshFrameUpdates();}}}
    public bool OneShot {get;set;}
    public bool Autostart {get;set;}
    private bool _paused;
    public bool Paused {get=>_paused;set{if(_paused!=value){_paused=value;RefreshFrameUpdates();}}}
    internal override FrameWork InternalFrameWork=>!_running||Paused?FrameWork.None:
        ProcessCallback==TimerProcessCallback.Physics?FrameWork.FixedInternal:FrameWork.IdleInternal;
    internal override void UpdateInternalFrame(double delta,double rawDelta,bool physics)=>Advance(IgnoreTimeScale?rawDelta:delta,physics);
    public bool IgnoreTimeScale {get;set;}
    public event Action? Timeout;
    public bool IsStopped()=>TimeLeft<=0;
    public void Start(double timeSec=-1)
    {
        if(!IsInsideTree())throw new InvalidOperationException("Timer.Start requires a node in the tree");
        if(timeSec>0)WaitTime=timeSec;
        _left=WaitTime;_running=true;RefreshFrameUpdates();
    }
    public void Stop(){_left=-1;_running=false;Autostart=false;RefreshFrameUpdates();}
    internal void StartIfAutomatic()
    {
        if(!Autostart)return;
        Start();Autostart=false;
    }
    internal void Advance(double elapsed,bool physics)
    {
        if(!_running||Paused||physics!=(ProcessCallback==TimerProcessCallback.Physics))return;
        _left-=elapsed;
        if(_left>=0)return;
        if(OneShot)Stop();
        else _left+=WaitTime; // At most one timeout each callback; carry overshoot.
        Timeout?.Invoke();
    }
}
