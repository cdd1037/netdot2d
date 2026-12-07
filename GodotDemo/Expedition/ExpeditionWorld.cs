using Godot;

namespace Demo.Expedition;

public partial class ExpeditionWorld:Node2D
{
    private const int BeaconX=112,BeaconY=64;
    private Node2D _pilot=null!;
    private Sprite2D _beacon=null!;
    private Label _objective=null!;
    private ProgressBar _progress=null!;
    private bool _found;
    private bool _holdAtBeacon;
    private bool _reportedMotion;
    private int _speed;
    private int _motionSteps;
    public Vector2 PilotPosition=>_pilot.Position;
    public int MotionSteps=>_motionSteps;
    public int TravelSpeed=>_speed;
    public override void _Ready()
    {
        _pilot=GetNode<Node2D>("Pilot");_beacon=GetNode<Sprite2D>("Beacon");
        _objective=GetNode<Label>("HUD/Objective");_progress=GetNode<ProgressBar>("HUD/Progress");
        var loaded=Checkpoint.Initial;
        bool resumed=ExpeditionSave.ResumeRequested&&ExpeditionSave.TryRead(out loaded);
        ExpeditionSave.ResumeRequested=false;
        _found=loaded.Found;_speed=loaded.Speed;_pilot.Position=new(loaded.X,loaded.Y);
        ApplyObjective();
        GD.Print($"TRAIL world restored={resumed} pos={loaded.X},{loaded.Y} signal={_found} speed={_speed}");
    }
    private void ApplyObjective()
    {
        _objective.Text=_found?"Beacon recovered":"Find the beacon";
        _progress.Value=_found?100:0;
    }
    public void ChangeSpeed(int speed)=>_speed=speed;
    public override void _PhysicsProcess(double delta)
    {
        Vector2 input=Input.GetVector("move_left","move_right","trail_up","trail_down");
        if(input==Vector2.Zero)_holdAtBeacon=false;
        if(input!=Vector2.Zero&&!_holdAtBeacon)
        {
            var next=_pilot.Position+input*(_speed*(float)delta);
            _pilot.Position=new(Math.Clamp(next.X,16,368),Math.Clamp(next.Y,16,240));
            _motionSteps++;
            if(!_reportedMotion){_reportedMotion=true;GD.Print("TRAIL moving");}
        }
        Vector2 distance=_pilot.Position-new Vector2(BeaconX,BeaconY);
        if(!_found&&MathF.Abs(distance.X)<=12&&MathF.Abs(distance.Y)<=12)
        {
            _found=true;_holdAtBeacon=true;
            _pilot.Position=new(BeaconX,BeaconY);
            CreateTween().TweenProperty(_beacon,"scale",new Vector2(.25f,.25f),.16);
            ApplyObjective();
            GD.Print("TRAIL beacon recovered");
        }
    }
    public void WriteCheckpoint()
    {
        var p=PilotPosition;
        var save=new Checkpoint((int)MathF.Round(p.X),(int)MathF.Round(p.Y),_found,_speed);
        ExpeditionSave.Write(save);
        GD.Print($"TRAIL saved pos={save.X},{save.Y} signal={save.Found} speed={save.Speed}");
    }
}
