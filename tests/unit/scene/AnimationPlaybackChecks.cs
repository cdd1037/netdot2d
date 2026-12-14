using Godot;

internal static partial class UnitChecks
{
    private static void AnimationPlaybackAudit()
    {
        using var tree=new SceneTree(_=>null);
        var root=new Node2D();
        var player=new AnimationPlayer();
        var target=new Node2D{Name="Target"};
        root.AddChild(player);root.AddChild(target);tree.Start(root);
        var bounce=new Animation{Length=1,LoopMode=Animation.LoopModeEnum.Pingpong};
        player.BindClip("bounce",bounce);

        player.PlayBackwards("bounce");player.Advance(1);
        Check(player.CurrentAnimationPosition==0&&player.GetPlayingSpeed()==1,"ping-pong reflects at exact lower endpoint");
        player.Seek(.5);player.Advance(2.5);
        Check(player.CurrentAnimationPosition==1&&player.GetPlayingSpeed()==-1,"ping-pong reflects at exact upper endpoint after multiple crossings");
        player.Advance(3);
        Check(player.CurrentAnimationPosition==0&&player.GetPlayingSpeed()==1,"ping-pong retains the correct direction across reverse multi-bounce advances");
        player.Seek(.125);player.Advance(3.125);
        Check(player.CurrentAnimationPosition==.75&&player.GetPlayingSpeed()==-1,"ping-pong preserves overshoot after multiple crossings");

        var hide=new Animation();
        hide.BindTrack("Target","visible",true,Animation.ValueKind.Boolean,[new(0,1,0),new(1,0,0)],false);
        hide.BindTrack("Target","position:x",false,false,[new(0,100,0)]);
        var next=new Animation();
        next.BindTrack("Target","position:x",false,false,[new(0,20,0)]);
        player.BindClip("hide",hide);player.BindClip("next",next);
        int finished=0;
        player.AnimationFinished+=_=>finished++;
        target.VisibilityChanged+=()=>
        {
            player.Play("next");
            player.Seek(0,true);
        };
        player.Play("hide");player.Advance(1);
        Check(player.IsPlaying()&&player.CurrentAnimation=="next"&&target.Position.X==20&&finished==0,
            "a reentrant pose change wins over remaining tracks and completion from the old animation");

        next.BindTrack("Target","position:y",false,false,[new(0,30,0)]);
        player.Advance(.125);
        Near(target.Position,new(20,30),"appended tracks invalidate resolved bindings on a playing clip");
        player.AssignedAnimation="hide";
        player.Seek(1);
        player.Stop();
        Check(player.IsPlaying()&&player.CurrentAnimation=="next"&&target.Visible&&target.Position.X==20,
            "Stop's reset pose must not stop a replacement started by a property callback");

        var frames=new SpriteFrames();
        frames.AddAnimation("other");
        frames.AddAnimation("empty");
        frames.AddFrame("default",null);frames.AddFrame("default",null);frames.AddFrame("other",null);
        var sprite=new AnimatedSprite2D{SpriteFrames=frames};
        sprite.PlayBackwards();
        sprite.Frame=1;
        Check(sprite.FrameProgress==1,"explicit frame selection starts at the end while playing backwards");
        sprite.Animation="empty";
        Check(!sprite.IsPlaying(),"switching AnimatedSprite2D to an empty clip stops playback");
        sprite.PlayBackwards("default");
        sprite.AnimationChanged+=()=>{if(sprite.Animation=="other")sprite.SpriteFrames=null;};
        sprite.Animation="other";
        Check(sprite.SpriteFrames is null&&!sprite.IsPlaying(),"changing the frame resource from AnimationChanged doesn't access stale frames");

        frames.SetAnimationLoopMode("default",SpriteFrames.LoopMode.Linear);
        sprite=new AnimatedSprite2D{SpriteFrames=frames};
        sprite.Play();sprite.SetFrameAndProgress(1,1);
        bool staleFrameCallback=false;
        sprite.FrameChanged+=()=>staleFrameCallback=true;
        sprite.AnimationLooped+=()=>sprite.SpriteFrames=null;
        sprite.Advance(.01);
        Check(!sprite.IsPlaying()&&!staleFrameCallback,"a loop callback that replaces the frames cancels the old playback notification");
        // Callback picks a phase without changing the animation name/resource.
        frames.AddFrame("other",null);
        sprite=new AnimatedSprite2D{SpriteFrames=frames};
        var switched=sprite;
        switched.AnimationChanged+=()=>switched.SetFrameAndProgress(1,.75f);
        switched.Animation="other";
        Check(switched.Frame==1&&switched.FrameProgress==.75f,
            "AnimationChanged can select the replacement frame and phase");

        var stopped=new AnimatedSprite2D{SpriteFrames=frames};
        stopped.Play();stopped.SetFrameAndProgress(1,1);
        int lateFrames=0;
        stopped.AnimationLooped+=stopped.Stop;
        stopped.FrameChanged+=()=>lateFrames++;
        stopped.Advance(.125);
        Check(!stopped.IsPlaying()&&lateFrames==0,"a stopped loop cannot emit a stale FrameChanged");

        ReentrantPlayerAndTree();
        ReentrantTweenRestart();
        Console.WriteLine("PASS animation ping-pong boundaries, reentrant poses and sprite signals");
    }

    private static void ReentrantPlayerAndTree()
    {
        using var tree=new SceneTree(_=>null);
        var root=new Node2D();
        var player=new AnimationPlayer{Name="Source"};
        var target=new Node2D{Name="Target"};
        var machinePlayer=new AnimationTree{AnimPlayer="../Source"};
        root.AddChild(player);root.AddChild(target);root.AddChild(machinePlayer);tree.Start(root);
        var old=new Animation();
        old.BindTrack("Target","visible",true,Animation.ValueKind.Boolean,[new(0,1,0),new(1,0,0)],false);
        old.BindTrack("Target","position:x",false,false,[new(0,100,0)]);
        var next=new Animation();
        next.BindTrack("Target","position:x",false,false,[new(0,20,0)]);
        player.BindClip("old",old);player.BindClip("next",next);tree.Flush();

        void SwitchOnly(){if(!target.Visible)player.Play("next");}
        target.VisibilityChanged+=SwitchOnly;
        player.Play("old");player.Advance(1);
        Check(player.CurrentAnimation=="next"&&target.Position.X==0,
            "Play without sampling invalidates later tracks of the old pose");
        player.Advance(.01);
        Check(target.Position.X==20,"the replacement samples normally on the next advance");
        target.VisibilityChanged-=SwitchOnly;

        target.Visible=true;target.Position=default;
        void SeekOnly(){if(!target.Visible)player.Seek(.25,false);}
        target.VisibilityChanged+=SeekOnly;
        player.Play("old");player.Advance(1);
        Check(player.CurrentAnimationPosition==.25&&target.Position.X==0,
            "Seek without sampling also invalidates the old pose");
        target.VisibilityChanged-=SeekOnly;
        player.Stop(keepState:true);

        var oldGraph=Graph("old");var nextGraph=Graph("next");
        var playback=(AnimationNodeStateMachinePlayback)machinePlayer.Get("parameters/playback").AsGodotObject()!;
        machinePlayer.TreeRoot=oldGraph;machinePlayer.Advance(0);target.Position=default;
        void ReplaceAfterFinish(string _)=>machinePlayer.TreeRoot=nextGraph;
        machinePlayer.AnimationFinished+=ReplaceAfterFinish;
        machinePlayer.Advance(1);
        Check(ReferenceEquals(machinePlayer.TreeRoot,nextGraph)&&playback.GetCurrentNode().Value=="Start"&&
            playback.GetCurrentPlayPosition()==0&&target.Visible&&target.Position.X==0,
            "changing AnimationTree in AnimationFinished cannot run its old pose or edges");
        machinePlayer.AnimationFinished-=ReplaceAfterFinish;
        machinePlayer.Advance(0);
        Check(playback.GetCurrentNode().Value=="next"&&target.Position.X==20,"replacement graph advances independently");

        machinePlayer.TreeRoot=oldGraph;machinePlayer.Advance(0);target.Position=default;
        void ReplaceWhileSampling(){if(!target.Visible)machinePlayer.TreeRoot=nextGraph;}
        target.VisibilityChanged+=ReplaceWhileSampling;
        machinePlayer.Advance(1);
        Check(playback.GetCurrentNode().Value=="Start"&&playback.GetCurrentPlayPosition()==0&&target.Position.X==0,
            "replacing AnimationTree in a property callback invalidates even the remaining pose tracks");
        target.VisibilityChanged-=ReplaceWhileSampling;

        var branch=new Node2D{Name="Branch"};
        var newTarget=new Node2D{Name="Target"};
        branch.AddChild(newTarget);root.AddChild(branch);
        machinePlayer.TreeRoot=oldGraph;machinePlayer.Advance(0);target.Position=default;
        target.VisibilityChanged+=()=>{if(!target.Visible)player.RootNode="../Branch";};
        machinePlayer.Advance(1);
        Check(target.Position.X==0&&newTarget.Position.X==0,
            "editing the linked player's pose root invalidates the tree's outstanding sample");
        machinePlayer.Advance(0);
        Check(newTarget.Position.X==100&&target.Position.X==0,"the following sample resolves its new root");

        var library=player.GetAnimationLibrary("")!;
        void ReplaceWhileRefreshing()=>machinePlayer.TreeRoot=nextGraph;
        player.AnimationListChanged+=ReplaceWhileRefreshing;
        library.AddAnimation("extra",new Animation());
        machinePlayer.Advance(.01);
        Check(playback.GetCurrentNode().Value=="Start"&&playback.GetCurrentPlayPosition()==0,
            "synchronous library notification cannot continue with a superseded state machine");
        player.AnimationListChanged-=ReplaceWhileRefreshing;

        player.Play("old");
        void SwitchWhileRefreshing()=>player.Play("next");
        player.AnimationListChanged+=SwitchWhileRefreshing;
        library.AddAnimation("extra2",new Animation());
        player.Seek(.25,false);
        Check(player.CurrentAnimation=="next"&&player.CurrentAnimationPosition==0,
            "seek cannot overwrite playback replaced during library refresh");
        player.AnimationListChanged-=SwitchWhileRefreshing;

        static AnimationNodeStateMachine Graph(string clip)
        {
            var machine=new AnimationNodeStateMachine();
            machine.AddNode(clip,new AnimationNodeAnimation{Animation=clip});
            machine.AddTransition("Start",clip,new()
            {
                AdvanceMode=AnimationNodeStateMachineTransition.AdvanceModeEnum.Auto
            });
            return machine;
        }
    }

    private static void ReentrantTweenRestart()
    {
        using var tree=new SceneTree(_=>null);
        var root=new Node2D();tree.Start(root);
        var frames=new FrameLoop(60);
        var state=new ActionState([]);
        int calls=0,parallel=0,finished=0;
        var tween=root.CreateTween().SetParallel();
        tween.TweenMethod(Callable.From<float>(_=>
        {
            if(++calls==1){tween.Stop();tween.Play();}
        }),0f,1f,.125);
        tween.TweenCallback(Callable.From(()=>{parallel++;}));
        tween.Finished+=()=>finished++;
        frames.Tick(tree.Root,state,.125);
        Check(calls==1&&parallel==0&&finished==0&&tween.IsRunning(),
            "stopping and replaying from a TweenMethod cancels the superseded parallel step");
        frames.Tick(tree.Root,state,.125);
        Check(calls==2&&parallel==1&&finished==1,
            "a method reset from its own final callback is called again on restart");

        var paused=root.CreateTween();
        int starts=0,steps=0,completions=0;
        paused.TweenCallback(Callable.From(()=>{starts++;}));
        paused.StepFinished+=_=>
        {
            if(++steps==1){paused.Stop();paused.Play();}
        };
        paused.Finished+=()=>completions++;
        frames.Tick(tree.Root,state,.01);
        Check(starts==1&&completions==0&&paused.IsRunning(),"StepFinished restart must not complete the new run");
        frames.Tick(tree.Root,state,.01);
        Check(starts==2&&completions==1,"the restarted Tween keeps its first step pending");
    }
}
