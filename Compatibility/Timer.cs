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
    public TimerProcessCallback ProcessCallback {get;set;}=TimerProcessCallback.Idle;
    public bool OneShot {get;set;}
    public bool Autostart {get;set;}
    public bool Paused {get;set;}
    public bool IgnoreTimeScale {get;set;}
    public event Action? Timeout;
    public bool IsStopped()=>TimeLeft<=0;
    public void Start(double timeSec=-1)
    {
        if(!IsInsideTree())throw new InvalidOperationException("Timer.Start requires a node in the tree");
        if(timeSec>0)WaitTime=timeSec;
        _left=WaitTime;_running=true;
    }
    public void Stop(){_left=-1;_running=false;Autostart=false;}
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
