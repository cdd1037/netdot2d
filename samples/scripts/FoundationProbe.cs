using Godot;

namespace Demo;

public partial class FoundationProbe:Node2D
{
    private AnimatedSprite2D _sprite=null!;
    private int _loops,_finishes,_ticks;
    private bool _switched,_tweenFinished,_timerFinished;
    public override void _Ready()
    {
        _sprite=GetNode<AnimatedSprite2D>("Sprite");
        var pawn=GetNode<Node2D>("Pawn");
        GD.Print($"BASE ready playing={_sprite.IsPlaying()} clip={_sprite.Animation} duration={_sprite.SpriteFrames!.GetFrameDuration("run",1):0.#}");
        _sprite.FrameChanged+=()=>GD.Print($"BASE frame {_sprite.Animation}:{_sprite.Frame}");
        _sprite.AnimationLooped+=()=>{_loops++;GD.Print("BASE loop");};
        _sprite.AnimationFinished+=()=>{_finishes++;GD.Print($"BASE animation finished stopped={!_sprite.IsPlaying()} frame={_sprite.Frame}");};

        var player=GetNode<AnimationPlayer>("Tracks");
        var trackPawn=GetNode<Node2D>("TrackPawn");
        player.AnimationFinished+=name=>GD.Print($"BASE track finished {name} pos={trackPawn.Position.X:0.#},{trackPawn.Position.Y:0.#}");
        player.Play("slide");
        player.Advance(0);
        player.Seek(.1,true);
        GD.Print($"BASE track midpoint pos={trackPawn.Position.X:0.#},{trackPawn.Position.Y:0.#}");
        player.Advance(.12);

        var tree=GetTree()!;
        tree.CreateTimer(.075,true,true).Timeout+=()=>
        {
            _timerFinished=true;GD.Print($"BASE timer fixed={Engine.IsInPhysicsFrame()}");
        };
        var tween=CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.TweenProperty(pawn,"position:x",18f,.11);
        tween.Parallel().TweenProperty(pawn,"rotation_degrees",90f,.08);
        tween.TweenInterval(.021);
        tween.TweenCallback(Callable.From(()=>GD.Print($"BASE tween pos={pawn.Position.X:0.#},{pawn.Position.Y:0.#} rot={pawn.RotationDegrees:0.#}")));
        tween.Finished+=()=>{_tweenFinished=true;GD.Print("BASE tween finished");};
    }
    public override void _Process(double delta)
    {
        if(_loops>0&&!_switched)
        {
            _switched=true;_sprite.PlayBackwards("once");
        }
        if(++_ticks<28)return;
        bool ok=_loops==1&&_finishes==1&&_timerFinished&&_tweenFinished&&!_sprite.IsPlaying();
        GD.Print($"BASE done={ok}");
        GetTree()!.Quit(ok?0:1);
    }
}
