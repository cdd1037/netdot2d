using Godot;

internal static partial class UnitChecks
{
    private static void ProcessOrder(ActionState state)
    {
        using(var priorities=new SceneTree(_=>null))
        {
            List<string> order=[];
            var parent=new ProcessOrderProbe("parent",order);
            var later=new ProcessOrderProbe("later",order);
            var textureService=new ProcessOrderProbe("texture",order){ProcessPriority=-100};
            parent.AddChild(later);parent.AddChild(textureService);
            priorities.Start(parent);
            var frames=new FrameLoop(60);
            frames.Tick(priorities.Root,state,1d/60);
            Check(order.SequenceEqual(new[]{"texture","parent","later"}),"resource service processes before scene consumers");
            order.Clear();
            textureService.ProcessPriority=1;
            frames.Tick(priorities.Root,state,1d/60);
            Check(order.SequenceEqual(new[]{"parent","later","texture"}),"priority changes affect next frame");
        }
        Console.WriteLine("PASS scene process priority and stable tree order");
    }

    private static void TweensAndTime(ActionState state)
    {
        using(var tree=new SceneTree(_=>null))
        {
            var target=new Node2D();
            tree.Start(target);
            var time=new FrameLoop(60);
            var tween=target.CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            tween.TweenProperty(target,"position:x",8f,.1);
            bool idle=false;
            tween.Finished+=()=>idle=!Engine.IsInPhysicsFrame();
            time.Tick(tree.Root,state,.05);
            Near(target.Position,new(2,0),"Tween midpoint uses quadratic easing");
            time.Tick(tree.Root,state,.05);
            Near(target.Position,new(8,0),"Tween exact destination");
            Check(idle&&!tween.IsValid(),"default idle tween completed");
        }
        Console.WriteLine("PASS Tween midpoint, exact destination, idle completion");
        using(var tree=new SceneTree(_=>null))
        {
            var unit=new Node2D();
            tree.Start(unit);
            var frames=new FrameLoop(60);
            var timer=tree.CreateTimer(.06,processAlways:false);
            var timeout1=unit.ToSignal(timer,SceneTreeTimer.SignalName.Timeout);
            var timeout2=unit.ToSignal(timer,SceneTreeTimer.SignalName.Timeout);
            var move=unit.CreateTween();
            move.TweenProperty(unit,"position:x",7f,.06);
            var landed=unit.ToSignal(move,Tween.SignalName.Finished);
            var interrupted=unit.CreateTween();
            interrupted.TweenInterval(.06);
            var unexpected=unit.ToSignal(interrupted,Tween.SignalName.Finished);
            interrupted.Kill();

            tree.Paused=true;frames.Tick(tree.Root,state,.09);
            Check(!timeout1.IsCompleted&&!timeout2.IsCompleted&&!landed.IsCompleted,"battle waits freeze on pause");
            tree.Paused=false;frames.Tick(tree.Root,state,.03);
            Check(!timeout1.IsCompleted&&!landed.IsCompleted,"no wait completes early");
            frames.Tick(tree.Root,state,.04);
            Check(timeout1.IsCompletedSuccessfully&&timeout2.IsCompletedSuccessfully&&landed.IsCompletedSuccessfully,
                "timeout and tween wake every waiter");
            Check(unit.Position.X==7f&&!unexpected.IsCompleted,"tween reaches destination; kill does not signal finished");
            Check(!unit.ToSignal(timer,SceneTreeTimer.SignalName.Timeout).IsCompleted,
                "timeout is one-shot, late subscription is not replayed");
        }
        Console.WriteLine("PASS awaited battle timers and tweens pause, finish, and stop without false signals");
        using(var tree=new SceneTree(_=>null))
        {
            var unit=new Node2D();
            tree.Start(unit);
            var frames=new FrameLoop(60);
            var scaled=unit.ToSignal(tree.CreateTimer(.055),SceneTreeTimer.SignalName.Timeout);
            var wall=unit.ToSignal(tree.CreateTimer(.055,ignoreTimeScale:true),SceneTreeTimer.SignalName.Timeout);
            var move=unit.CreateTween();
            move.TweenProperty(unit,"position:x",60f,.12);
            var prior=Engine.TimeScale;
            try
            {
                Engine.TimeScale=2;
                frames.Tick(tree.Root,state,.03);
                Check(Engine.GetMainLoop()==tree&&scaled.IsCompletedSuccessfully&&!wall.IsCompleted,
                    "TimeScale advances game time without changing wall timers");
                Near(unit.Position,new(30,0),"scaled battle tween");
                frames.Tick(tree.Root,state,.03);
                Check(wall.IsCompletedSuccessfully,"ignoreTimeScale timer reaches wall time");
                Near(unit.Position,new(60,0),"scaled tween reached end");
            }
            finally {Engine.TimeScale=prior;}
            Performance.AddCustomMonitor("test/item",Callable.From(()=>45L));
            Check(Performance.HasCustomMonitor("test/item")&&Performance.GetCustomMonitor("test/item").AsInt64()==45,
                "numeric diagnostic monitor");
            Performance.RemoveCustomMonitor("test/item");
        }
        Console.WriteLine("PASS game time scale, unscaled timers and numeric diagnostic monitors");
        using(var tree=new SceneTree(_=>null))
        {
            var owner=new Node2D();tree.Start(owner);
            var frames=new FrameLoop(60);
            var tint=Colors.White;
            var offset=Vector2.Zero;
            float strength=0;
            int callbacks=0;
            var method=owner.CreateTween().SetParallel();
            method.TweenMethod(Callable.From<float>(value=>strength=value),0f,1f,.12);
            method.TweenMethod(Callable.From<Color>(value=>tint=value),Colors.White,new Color(.2f,.4f,.6f,0),.12);
            method.TweenMethod(Callable.From<Vector2>(value=>offset=value),Vector2.Zero,new Vector2(8,4),.12)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            method.Chain().TweenCallback(Callable.From(()=>{callbacks++;}));
            frames.Tick(tree.Root,state,.06);
            Check(MathF.Abs(strength-.5f)<1e-5f&&MathF.Abs(tint.R-.6f)<1e-5f&&MathF.Abs(tint.A-.5f)<1e-5f&&callbacks==0,
                "method tweens interpolate scalar and color concurrently");
            Near(offset,new(2,1),"typed method quad easing");
            frames.Tick(tree.Root,state,.06);
            Check(strength==1f&&tint==new Color(.2f,.4f,.6f,0)&&callbacks==1,"method tween exact endpoints and chained callback");
            Near(offset,new(8,4),"typed method vector endpoint");
            var elastic=owner.CreateTween();
            elastic.TweenMethod(Callable.From<float>(value=>strength=value),0f,1f,1)
                .SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
            frames.Tick(tree.Root,state,.1);frames.Tick(tree.Root,state,.1);
            Check(MathF.Abs(strength-1.125f)<1e-5f,"typed method permits elastic overshoot");
        }
        Console.WriteLine("PASS typed method tweens and concurrent story transitions");
        using(var tree=new SceneTree(_=>null))
        {
            var drawer=new TextureRect();
            var popup=new Node2D();
            drawer.AddChild(popup);
            tree.Start(drawer);
            var frames=new FrameLoop(60);
            var motion=drawer.CreateTween().SetParallel();
            motion.TweenProperty(drawer,"position:x",30f,1).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            motion.TweenProperty(popup,"position:y",-100f,1).SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
            motion.TweenProperty(popup,"scale",new Vector2(1.3f,1.3f),1).SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
            for(int i=0;i<12;i++)frames.Tick(tree.Root,state,1d/60);
            Near(drawer.Position,new(14.64f,0),"drawer Control cubic tween");
            Near(popup.Position,new(0,-112.5f),"float text elastic overshoot");
            Near(popup.Scale,new(1.225225f,1.225225f),"float text expo scale");
            for(int i=0;i<48;i++)frames.Tick(tree.Root,state,1d/60);
            Near(popup.Position,new(0,-100),"float text end clamped exactly");
            Near(popup.Scale,new(1.3f,1.3f),"float text final scale");
        }
        Console.WriteLine("PASS battle drawer Control position and elastic/expo floating text");
        using(var tree=new SceneTree(_=>null))
        {
            var world=new Probe();
            var menu=new Probe{ProcessMode=Node.ProcessModeEnum.Always};
            var frozen=new Probe{ProcessMode=Node.ProcessModeEnum.Disabled};
            var gated=new Probe{ProcessMode=Node.ProcessModeEnum.WhenPaused};
            world.AddChild(menu);world.AddChild(frozen);frozen.AddChild(gated);tree.Start(world);
            var time=new FrameLoop(60);
            var timer=tree.CreateTimer(.01,processAlways:false);
            var alwaysTimer=tree.CreateTimer(.01);
            bool finished=false,always=false;
            timer.Timeout+=()=>finished=true;
            alwaysTimer.Timeout+=()=>always=true;
            tree.Paused=true;time.Tick(tree.Root,state,1.0/60);
            Check(world.Frames==0&&menu.Frames==1&&frozen.Frames==0&&gated.Frames==1&&always&&!finished,"pause dispatch and timer modes");
            tree.Paused=false;time.Tick(tree.Root,state,1.0/60);
            Check(world.Frames==1&&menu.Frames==2&&gated.Frames==1&&finished,"resume dispatch");
        }
        Console.WriteLine("PASS scene pause, inherited processing and pause-aware timers");
    }

    private static void FrameWaiters()
    {
        {
            var frameTree=new SceneTree(_=>null);var n=new Node();frameTree.Start(n);
            var clock=new FrameLoop(60);var states=new ActionState([]);
            var process=n.ToSignal(frameTree,SceneTree.SignalName.ProcessFrame);
            var physics=n.ToSignal(frameTree,SceneTree.SignalName.PhysicsFrame);
            clock.Tick(frameTree.Root,states,1.0/120);
            Check(process.IsCompletedSuccessfully&&!physics.IsCompleted,"process is independent of fixed frame");
            clock.Tick(frameTree.Root,states,1.0/120);Check(physics.IsCompletedSuccessfully,"physics wait emitted on fixed frame");
            var pending=n.ToSignal(frameTree,SceneTree.SignalName.ProcessFrame);
            frameTree.Dispose();
            Check(pending.IsCanceled&&!GodotObject.IsInstanceValid(frameTree),"disposing tree cancels frame awaiters");
        }
        Console.WriteLine("PASS process/physics frame waiters and cancellation");
    }
}
