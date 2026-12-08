using Godot;
using Timer=Godot.Timer;

namespace Demo;

public partial class TimerProbe : Node
{
    private Timer _pulse=null!,_once=null!;
    private int _ticks,_pulses,_shots,_frames;
    private double _pausedLeft;
    public override void _Ready()
    {
        _pulse=GetNode<Timer>("Pulse");_once=GetNode<Timer>("Once");
        GD.Print($"TIMER ready auto-cleared={!_pulse.Autostart&&!_once.Autostart} running={!_pulse.IsStopped()&&!_once.IsStopped()}");
        _pulse.Timeout+=()=>
        {
            GD.Print($"TIMER pulse {++_pulses} fixed={Engine.IsInPhysicsFrame()}");
            if(_pulses==2)_pulse.Stop();
        };
        _once.Timeout+=()=>
        {
            GD.Print($"TIMER shot {++_shots} idle={!Engine.IsInPhysicsFrame()} stopped={_once.IsStopped()}");
            if(_shots==1)_once.Start(.12);
        };
        _pulse.SetPhysicsProcess(false); // Internal timer dispatch is independent from a script's callback.
    }
    public override void _PhysicsProcess(double delta)
    {
        _ticks++;
        if(_ticks==2){_pausedLeft=_pulse.TimeLeft;_pulse.Paused=true;GD.Print("TIMER paused");}
        if(_ticks==5){GD.Print($"TIMER resume unchanged={_pulse.TimeLeft==_pausedLeft}");_pulse.Paused=false;}
    }
    public override void _Process(double delta)
    {
        if(++_frames<24)return;
        bool ok=_pulses==2&&_shots==2&&_pulse.IsStopped()&&_once.IsStopped()&&Math.Abs(_once.WaitTime-.12)<.0001;
        GD.Print($"TIMER done stopped={ok}");
        GetTree()!.Quit(ok?0:1);
    }
}
