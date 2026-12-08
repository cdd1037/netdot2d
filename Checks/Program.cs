using Godot;
using NetDot2D.Runtime;
CleanupCheck.Run();
{
    var before=CanvasSurface.Fit(new(true),320,200,352,200);
    var after=CanvasSurface.Fit(new(true),320,200,704,400);
    var oldPixels=WindowPixels.Measure(352,200,352,200);
    var newPixels=WindowPixels.Measure(704,400,352,200);
    var pointer=new Vector2(284,44);
    Near(before.ToLogical(oldPixels.ToPixels(pointer)),new(268,44),"letterbox hit at 1x");
    Near(after.ToLogical(newPixels.ToPixels(pointer)),new(268,44),"stationary pointer hit after 2x DPI");
    Near(newPixels.ToPoints(after.Transform*new Vector2(268,44)),pointer,"IME and window coordinates invert draw position");
    var scaleOnly=WindowPixels.Measure(704,400,528,320);
    Near(after.ToLogical(scaleOnly.ToPixels(new(426,70.4f))),new(268,44),"nonuniform point scale with unchanged framebuffer");
    var odd=CanvasSurface.Fit(new(true),320,200,705,400);
    Near(odd.ToLogical(new(32,88)),new(-.5f,44),"last pixel of odd letterbox remains outside");
    Near(odd.ToLogical(new(33,88)),new(0,44),"first viewport pixel at odd letterbox edge");
}
Console.WriteLine("PASS window points, fractional DPI, stationary cursor and odd letterbox edges");
using(var tree=new SceneTree(_=>null))
{
    var outer=new Theme();
    outer.SetTypeVariation("Dense","Accent");
    outer.SetTypeVariation("Accent","Button");
    outer.SetConstant("marker","Accent",28);
    outer.SetConstant("marker","Control",17);
    outer.SetConstant("marker","Label",82);
    var inner=new Theme();
    inner.SetConstant("marker","Button",11);
    tree.ProjectTheme=new Theme();
    tree.ProjectTheme.SetConstant("marker","Button",7);
    var baseControl=new Control{Theme=outer};
    var scope=new Control{Theme=inner};
    baseControl.AddChild(scope);
    var target=new ThemedProbe{ThemeTypeVariation="Dense"};
    scope.AddChild(target);
    var gap=new Node2D();
    scope.AddChild(gap);
    var isolated=new Button{ThemeTypeVariation="Dense"};
    gap.AddChild(isolated);
    tree.Start(baseControl);
    Check(target.GetThemeConstant("marker")==11,"nearer native theme precedes ancestor variation");
    scope.Theme=null;
    Check(target.GetThemeConstant("marker","Dense")==28,"variation chain from native class of C# subclass");
    target.AddThemeConstantOverride("marker",33);
    Check(target.GetThemeConstant("marker")==33&&target.GetThemeConstant("marker","Label")==82,
        "local override applies only to own native scope");
    target.RemoveThemeConstantOverride("marker");
    Check(isolated.GetThemeConstant("marker")==7,"non-control boundary falls back to project theme");
    outer.ClearTypeVariation("Dense");
    Check(target.GetThemeConstant("marker")==17,"undefined variation falls back to native base type");
    bool rejected=false;
    try{outer.SetTypeVariation("Button","Accent");}catch(ArgumentException){rejected=true;}
    Check(rejected,"cyclic theme variation rejected");
}
Console.WriteLine("PASS ordered theme scopes, native script base, variation chains and project fallback");
{
    var slider=new HSlider{Size=new(100,20),Position=new(14,10),Scale=new(2,2),
        CenterGrabber=false,GrabberSpan=12,MinValue=0,MaxValue=100,Step=0};
    var transform=slider.GetGlobalTransformWithCanvas();
    var down=transform*new Vector2(50,10);
    slider.BeginDrag(down.X,down.Y);
    Check(Math.Abs(slider.Value-50)<.001,"scaled slider click maps to local axis");
    var moved=transform*new Vector2(72,10);
    slider.MoveDrag(moved.X,moved.Y);
    Check(Math.Abs(slider.Value-75)<.001,"scaled slider drag uses consistent travel");
}
Console.WriteLine("PASS scaled slider click and drag remain in the local axis");
var state=new ActionState([new("go",.2f,[new(1,68),new(0,4194321)]),new("fire",.2f,[new(2,1)])]);
Input.UseState(state);
var root=new Probe();
var loop=new FrameLoop(60);
Check(InputMap.HasAction("fire")&&InputMap.ActionGetDeadzone("go")==.2f,"map");
state.Key(68,68,true);
loop.Tick(root,state,1.0/120);  // Process only; fixed edge must remain pending.
Check(root.ProcessDown==1 && root.FixedDown==0 && Input.IsActionPressed("go"),"pending physics press");
loop.Tick(root,state,1.0/120);
Check(root.ProcessDown==1 && root.FixedDown==1,"fixed press consumed once");
state.Key(4194321,4194321,true);
state.Key(68,68,false);
loop.Tick(root,state,1.0/60);
Check(Input.IsActionPressed("go")&&root.ProcessUp==0&&root.FixedUp==0,"two bindings keep held");
state.Reset();                 // e.g. lost window focus.
loop.Tick(root,state,1.0/30);  // exactly 2 physics calls, one release edge.
Check(!Input.IsActionPressed("go")&&root.ProcessUp==1&&root.FixedUp==1&&root.FixedSteps==4,"reset and fixed cadence");
state.Mouse((int)MouseButton.Middle,true);
state.Mouse((int)MouseButton.Right,true);
state.Mouse((int)MouseButton.Right,false);
Check(Input.IsMouseButtonPressed(MouseButton.Middle)&&Input.GetMouseButtonMask()==MouseButtonMask.Middle,"raw mouse mask");
state.Reset();
Check(!Input.IsMouseButtonPressed(MouseButton.Middle)&&Input.GetMouseButtonMask()==0,"raw mouse reset");
state.Mouse(1,true);state.Mouse(1,false); // A short tap between frames retains both edges.
loop.Tick(root,state,1.0/120);
Check(root.FireTap==1 && root.FixedFireTap==0 && !Input.IsActionPressed("fire"),"idle short tap with no fixed tick");
loop.Tick(root,state,1.0/30);
Check(root.FireTap==1 && root.FixedFireTap==1 && root.FixedSteps==6,"tap persists for exactly one of two fixed ticks");
root.SetProcess(false);root.SetPhysicsProcess(false);
loop.Tick(root,state,1.0/60);
Check(root.FixedSteps==6 && root.Frames==6,"processing disabled");
Console.WriteLine("PASS input edges, multiple bindings, focus reset, short mouse tap and fixed cadence");
var routed=new InputEventKey{Pressed=true,PhysicalKeycode=Key.D,Keycode=Key.F,CtrlPressed=true};
Check(routed.IsActionPressed("go")&&!routed.IsActionPressed("go",exactMatch:true)
      &&!routed.IsActionPressed("ui_cancel"),"action matches actual physical event and modifier exactness");
var repeat=new InputEventKey{Pressed=true,Keycode=Key.Enter,Echo=true};
Check(!repeat.IsActionPressed("ui_text_submit")&&repeat.IsActionPressed("ui_text_submit",allowEcho:true),
    "project-independent default submit action respects echo");
Console.WriteLine("PASS event-specific input actions, modifiers and echo");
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
var affine=new Transform2D(.8f,new Vector2(-2,3),.25f,new Vector2(12,14));
var pivot=new Node2D{Transform=affine};
var child=new Node2D{Position=new(4,-3),Rotation=-.5f};
pivot.AddChild(child);
var checkPoint=new Vector2(0.75f,-6.25f);
Near(pivot.ToGlobal(checkPoint),affine*checkPoint,"affine setter with skew and reflection");
Near(child.ToGlobal(checkPoint),affine*(child.Transform*checkPoint),"affine composition");
Near(child.ToLocal(child.ToGlobal(checkPoint)),checkPoint,"affine inverse");
child.GlobalPosition=new(26,101);
Near(child.GlobalPosition,new(26,101),"global position setter");
using(var tree=new SceneTree(_=>null){ViewportSize=new(320,200)})
{
    var old=new Node2D();
    var camera=new Camera2D{Position=new(30,40),Zoom=new(2,3)};
    old.AddChild(camera);tree.Start(old);
    Check(camera.IsCurrent(),"scene camera installed");
    Near(tree.CanvasTransform*camera.GlobalPosition,new(160,100),"center camera map");
    var incoming=new Node2D();
    var next=new Camera2D{Position=new(-5,0)};
    incoming.AddChild(next);
    tree.ChangeSceneToPacked(new PackedScene(()=>incoming));
    Check(!camera.IsCurrent()&&tree.CanvasTransform==Transform2D.Identity,"camera cleared on scene detach");
    tree.Flush();
    Check(next.IsCurrent()&&camera.IsFreed,"new scene camera installed");
    tree.ViewportSize=new(448,264);
    Near(tree.CanvasTransform*next.GlobalPosition,new(224,132),"viewport resize recenter");
}
Console.WriteLine("PASS affine composition/inverse, camera handoff at scene changes, and viewport recenter");
using(var tree=new SceneTree(_=>null){ViewportSize=new(320,200)})
{
    var camera=new Camera2D{Position=new(100,100),Zoom=new(2,2),LimitLeft=0,LimitTop=0,
        LimitRight=240,LimitBottom=200,LimitSmoothed=true,PositionSmoothingEnabled=true,
        PositionSmoothingSpeed=6,ProcessCallback=Camera2D.Camera2DProcessCallback.Physics};
    tree.Start(camera);
    var frames=new FrameLoop(60);
    camera.Position=new(400,160);
    Near(camera.GetTargetPosition(),new(160,150),"soft limits constrain target");
    frames.Tick(tree.Root,state,1d/120);
    Near(camera.GetScreenCenterPosition(),new(100,100),"idle does not advance fixed smoothing");
    frames.Tick(tree.Root,state,1d/120);
    Near(camera.GetScreenCenterPosition(),new(106,105),"one fixed smoothing step");
    camera.ForceUpdateScroll();
    _=tree.CanvasTransform;
    Near(camera.GetScreenCenterPosition(),new(106,105),"view reads do not double-step smoothing");
    camera.ResetSmoothing();
    Near(camera.GetScreenCenterPosition(),new(160,150),"reset jumps to bounded target");
    camera.ProcessCallback=Camera2D.Camera2DProcessCallback.Idle;
    camera.Position=new(80,50);
    frames.Tick(tree.Root,state,1d/120);
    Near(camera.GetScreenCenterPosition(),new(156,145),"idle smoothing uses render delta");
    camera.Offset=new(3,-4);
    camera.PositionSmoothingEnabled=false;
    camera.LimitSmoothed=false;
    camera.LimitRight=100;
    Near(camera.GetScreenCenterPosition(),new(53,46),"undersized limits center view before applying offset");
}
Console.WriteLine("PASS camera limits, offset, fixed/idle smoothing and reset");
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
Console.WriteLine("PASS JYXR typed method tweens and concurrent story transitions");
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
using(var tree=new SceneTree(_=>null))
{
    var scroll=new ScrollContainer
    {
        HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled,
        VerticalScrollMode=ScrollContainer.ScrollMode.ShowNever,
        Offsets=[20,10,100,80],
        FollowFocus=true
    };
    var content=new Control{CustomMinimumSize=new(60,160),HorizontalFlags=3};
    var inner=new Control{ClipContents=true,Offsets=[0,70,40,110]};
    var button=new Button{Offsets=[-5,-10,55,50]};
    tree.Start(scroll);scroll.AddChild(content);content.AddChild(inner);inner.AddChild(button);
    Layout2D.Arrange(tree.Root,new(320,200));
    Check(!scroll.GetVScrollBar().Visible&&scroll.GetVScrollBar().Page==70,"hidden scrollbar retains content page");
    Check(scroll.ScrollWheel(0,-1,false),"hidden vertical scrollbar scrolls");
    scroll.ScrollVertical=65;
    Check(content.Position.Y==-65&&button.AncestorClip()==new UiRect(20,15,40,40),"composed clipping follows scroll");
    Check(!button.HasVisiblePoint(18,25)&&button.HasVisiblePoint(25,25),"clipped input geometry");
    var preview=new Node2D();
    var sprite=new Sprite2D();
    inner.AddChild(preview);preview.AddChild(sprite);
    Check(preview.AncestorClip()==new UiRect(20,15,40,40)&&sprite.AncestorClip()==preview.AncestorClip(),
        "Node2D and Sprite2D inherit the clipped bounds across mixed canvas ancestry");
    var layer=new CanvasLayer();
    var overlay=new Node2D();
    preview.AddChild(layer);layer.AddChild(overlay);
    Check(overlay.AncestorClip() is null,"a new canvas layer does not inherit the preceding clip");
    scroll.ScrollVertical=int.MaxValue;Check(scroll.ScrollVertical==90,"vertical scroll clamps to content");
}
Console.WriteLine("PASS hidden scrollbar, bounds clamping and nested input/render clip");
using(var img=Image.CreateFromData(3,2,false,Image.Format.Rgba8,[40,50,60,200,40,50,60,200,40,50,60,200,
    40,50,60,200,40,50,60,200,40,50,60,200]))
{
    img.Resize(13,17,Image.Interpolation.Lanczos);
    Check(img.GetData().Chunk(4).All(p=>p.SequenceEqual(new byte[]{40,50,60,200})),"Lanczos preserves constant color and alpha");
    img.Resize(1,1,Image.Interpolation.Lanczos);
    Check(img.GetData().SequenceEqual(new byte[]{40,50,60,200}),"downscale maintains pixel layout");
}
using(var spriteSheet=new Texture2D("sheet",96,44))
{
    var sheet=new Sprite2D {Texture=spriteSheet,Hframes=3,Vframes=2,Frame=4};
    Check(sheet.GetFrameRegion()==new Rect2(32,22,32,22),"sprite sheet frame uses correct row and column");
}
Console.WriteLine("PASS scoped image resize and sprite sheet rectangles");
var cachedCanvas=new RedrawProbe();
Check(cachedCanvas.DrawList().Count==1&&cachedCanvas.DrawList().Count==1&&cachedCanvas.Draws==1,"retained draw tape is reused");
cachedCanvas.QueueRedraw();
Check(cachedCanvas.DrawList().Count==1&&cachedCanvas.Draws==2,"redraw replaces rather than appends");
using(var l8=Image.CreateFromData(1,1,false,Image.Format.L8,[85]))
using(var rgb=Image.CreateFromData(1,1,false,Image.Format.Rgb8,[80,45,60]))
using(var tex=ImageTexture.CreateFromImage(l8))
{
    Check(tex.Pixels.SequenceEqual(new byte[]{85,85,85,255}),"L8 to RGBA8");
    tex.Update(rgb);
    Check(tex.Revision==1&&tex.Pixels.SequenceEqual(new byte[]{80,45,60,255}),"RGB8 update");
}
Console.WriteLine("PASS retained draw invalidation and raw texture formats");
using(var positioned=new SceneTree(_=>null){ViewportSize=new(160,100)})
{
    var area=new Control{Offsets=[10,10,150,90]};
    var label=new Label{Anchors=[.5f,0,.5f,0],Offsets=[4,5,44,25]};
    area.AddChild(label);positioned.Start(area);
    Layout2D.Arrange(positioned.Root,positioned.ViewportSize);
    label.Position=new(18,19);label.Size=new(60,27);
    var settings=new LabelSettings{FontSize=16};
    label.LabelSettings=settings;
    long revision=Control.LayoutRevision;
    settings.FontSize=24;
    Check(Control.LayoutRevision>revision,"mutating shared LabelSettings invalidates layout");
    Layout2D.Arrange(positioned.Root,positioned.ViewportSize);
    Check(label.Position==new Vector2(18,19)&&label.Size==new Vector2(60,27),"script geometry survives layout");
}
Console.WriteLine("PASS script-authored Control geometry and invalidation of shared LabelSettings");
var atlasOwner=new Node();
var atlasNode=new Node();
using(var scene=new SceneTree(_=>null))
{
    atlasOwner.AddChild(atlasNode);scene.Start(atlasOwner);
    int exited=0;atlasNode.TreeExiting+=()=>exited++;
    atlasOwner.RemoveChild(atlasNode);atlasNode.Free();
    Check(exited==1&&!GodotObject.IsInstanceValid(atlasNode),"tree exit signal and freed state");
}
using(var physical=new Texture2D("test",20,10))
using(var atlas=new AtlasTexture{Atlas=physical,Region=new(5,0,8,10),FilterClip=true})
using(var view=new AtlasTexture{Atlas=atlas,Region=new(2,0,4,10)})
{
    Check(TextureRegions.Resolve(view,new(0,0,60,10),new Rect2(-1,0,6,10),false,out var img,out var dst,out var src,out bool clip)
        &&img==physical&&dst==new Rect2(10,0,40,10)&&src==new Rect2(7,0,4,10)&&clip,"nested partial source and retained clip");
}
Console.WriteLine("PASS tree-exiting/free and nested atlas geometry");
using(var windowTree=new SceneTree(_=>null))
{
    var branch=new Node();windowTree.Start(branch);
    var window=branch.GetWindow()!;
    int sizes=0,closes=0;window.SizeChanged+=()=>sizes++;window.CloseRequested+=()=>closes++;
    windowTree.ViewportSize=new(320,200);windowTree.ViewportSize=new(320,200);
    windowTree.AutoAcceptQuit=false;window.RequestClose();
    Check(sizes==1&&window.Size==new Vector2I(320,200)&&closes==1&&!windowTree.QuitRequested,"root logical resize and closable by request");
    windowTree.AutoAcceptQuit=true;window.RequestClose();
    Check(closes==2&&windowTree.QuitRequested,"opt-in root auto close");
}
Console.WriteLine("PASS root viewport drives Window size/close notifications");
using(var focusTree=new SceneTree(_=>null))
{
    var log=new List<string>();
    var parent=new NotificationProbe(what=>log.Add("parent:"+what));
    var removed=new NotificationProbe(what=>log.Add("removed:"+what));
    var attached=new NotificationProbe(what=>log.Add("child:"+what));
    parent.AddChild(removed);parent.AddChild(attached);focusTree.Start(parent);
    focusTree.NotifyApplicationFocus(true);
    parent.RemoveChild(removed);
    focusTree.NotifyApplicationFocus(false);
    Check(log.SequenceEqual(new[]{"parent:2016","removed:2016","child:2016","parent:2017","child:2017"}),
        "application focus propagates in tree order, excluding detached nodes");
}
Console.WriteLine("PASS application focus notification order and detachment");
using(var sheet=new Texture2D("nine-slice",20,10))
using(var style=new StyleBoxTexture{Texture=sheet,TextureMarginLeft=2,TextureMarginRight=2,
    AxisStretchHorizontal=StyleBoxTexture.AxisStretchMode.Tile})
{
    Check(style.GetMinimumSize()==new Vector2(4,0),"implicit margins follow decorative texture");
    style.ContentMarginLeft=1;
    Check(style.GetOffset()==new Vector2(1,0)&&style.GetMinimumSize()==new Vector2(3,0),"content margins independent of decoration");
    var (image,tile)=style.SliceRegions(new(0,0,21,10));
    Check(image==sheet&&tile.Count==4&&tile[2].Target==new Rect2(18,0,1,10)&&tile[2].Source==new Rect2(2,0,1,10),
        "partial tile keeps its source density");
}
Console.WriteLine("PASS nine-patch margin fallback and partial tile");
using(var icon=new Texture2D("fixture",96,48))
using(var chrome=new StyleBoxEmpty{ContentMarginLeft=8,ContentMarginRight=8,ContentMarginTop=4,ContentMarginBottom=4})
{
    var iconButton=new Button{Icon=icon,ExpandIcon=true};
    iconButton.AddThemeConstantOverride("icon_max_width",64);
    iconButton.AddThemeStyleboxOverride("normal",chrome);
    iconButton.AddThemeColorOverride("icon_hover_color",Colors.Green);
    Check(iconButton.FitIcon(new(87,62))==new Vector2(64,32)&&
        iconButton.FitIcon(new(87,24))==new Vector2(48,24),"aspect-preserving icon fit and max width");
    Check(iconButton.StyleOverride("normal")==chrome&&iconButton.IconTint("hover")==Colors.Green&&
        iconButton.IconTint("disabled").A==.4f,"state style and icon modulation");
    iconButton.RemoveThemeConstantOverride("icon_max_width");
    iconButton.RemoveThemeStyleboxOverride("normal");
    iconButton.RemoveThemeColorOverride("icon_hover_color");
    Check(iconButton.FitIcon(new(87,62))==new Vector2(87,44)&&iconButton.StyleOverride("normal") is null&&
        iconButton.IconTint("hover")==Colors.White,"removing icon overrides restores defaults");
}
Console.WriteLine("PASS button icon fit and state overrides");
using(var skinTexture=new Texture2D("fixture",16,6))
using(var thumb=new ManagedStyleProbe(skinTexture){ContentMarginTop=6,ContentMarginBottom=6})
using(var emptyIcon=new ImageTexture())
{
    var bar=new VScrollBar{MaxValue=100,Page=20,Value=20,Size=new(16,132)};
    bar.AddThemeStyleboxOverride("scroll",new StyleBoxEmpty());
    bar.AddThemeStyleboxOverride("grabber",thumb);
    bar.AddThemeIconOverride("increment",emptyIcon);
    bar.AddThemeIconOverride("decrement",emptyIcon);
    Check(bar.Visible&&bar.TrackArea==120&&bar.GrabberStart==24&&bar.GrabberLength==36,"standalone scroll geometry");
    int draws=0;
    var destination=new Rect2(0,bar.GrabberStart,16,6);
    thumb.DrawCustom(destination,(texture,rect,source,tint,clip)=>
    {
        Check(texture==skinTexture&&rect==destination&&source==new Rect2(0,0,16,6)&&tint==Colors.White&&clip,
            "managed StyleBox texture region");
        draws++;
    });
    Check(draws==1&&!thumb.Saved.IsValid,"managed StyleBox draw handle expires after callback");
}
Console.WriteLine("PASS standalone scrollbar geometry and managed StyleBox region");
using(var editorTree=new SceneTree(_=>null))
{
    var field=new LineEdit{Text="A😊e\u0301中",MaxLength=8};editorTree.Start(field);
    int changed=0;string? submitted=null;
    field.TextChanged+=_=>changed++;
    field.TextSubmitted+=s=>submitted=s;
    Check(field.GetPreviousCompositeCharacterColumn(4)==2&&field.GetNextCompositeCharacterColumn(2)==4,
        "line caret uses Unicode scalars and composite character boundaries");
    field.Select(1,2);field.CommitText("北");
    Check(field.Text=="A北e\u0301中"&&field.CaretColumn==2&&changed==1,"Unicode replacement emits one signal");
    field.CaretColumn=4;
    field.EditKey(new InputEventKey{Pressed=true,Keycode=Key.Backspace});
    editorTree.Flush();
    Check(field.Text=="A北中"&&field.CaretColumn==2&&changed==2,"backspace removes one composite character without duplicate deferred event");
    field.EditKey(new InputEventKey{Pressed=true,Keycode=Key.Enter});
    Check(submitted=="A北中","line submission");
    field.Text="静默";field.CaretColumn=2;field.InsertTextAtCaret("更新");
    Check(changed==2&&!field.HasSelection()&&field.Text=="静默更新","programmatic insert and set stay silent");
}
Console.WriteLine("PASS scalar caret, composite deletion, Unicode commit and LineEdit signals");
using(var numberTree=new SceneTree(_=>null))
{
    var spin=new SpinBox{MinValue=0,MaxValue=80,Value=20,Step=1,Suffix="px"};
    numberTree.Start(spin);
    var edit=spin.GetLineEdit();var changes=new List<double>();
    spin.ValueChanged+=changes.Add;
    Check(edit.Text=="20 px"&&edit.Parent==spin,"numeric control owns the inner LineEdit");
    edit.Text="14.7";spin.Apply();
    Check(spin.Value==15&&edit.Text=="15 px","Apply rounds to the configured step");
    edit.Text="invalid";spin.Apply();
    Check(spin.Value==15&&edit.Text=="15 px","invalid text reverts without emitting");
    spin.SetValueNoSignal(71);
    Check(edit.Text=="71 px"&&changes.SequenceEqual(new[]{15.0}),"silent range update synchronizes text");
    spin.UpdateOnTextChanged=true;
    edit.SelectAll();edit.CommitText("999");
    Check(spin.Value==80&&changes.SequenceEqual(new[]{15.0,80.0}),"live typing obeys max range");
}
Console.WriteLine("PASS SpinBox range, dirty input, suffix, silent synchronization and live clamp");
using(var listTree=new SceneTree(_=>null))
{
    var list=new ItemList{Size=new(100,62),SelectMode=ItemList.SelectModeEnum.Toggle};
    listTree.Start(list);
    var toggled=new List<(long,bool)>();list.MultiSelected+=(i,on)=>toggled.Add((i,on));
    for(int i=0;i<7;i++)
    {
        int index=list.AddItem($"Entry {i}");
        list.SetItemMetadata(index,index==0?(Variant)"source-id":index+100);
    }
    Check(list.GetItemMetadata(0).AsString()=="source-id"&&list.GetItemMetadata(1).AsInt32()==101&&
        list.GetItemMetadata(1).VariantType==Variant.Type.Int,"stable typed row metadata");
    list.Select(1,false);Check(toggled.Count==0,"programmatic selection is silent");
    list._GuiInput(new InputEventMouseButton{Position=new(12,10),ButtonIndex=MouseButton.Left,Pressed=true});
    Check(list.GetSelectedItems().SequenceEqual(new[]{0,1})&&toggled.SequenceEqual(new[]{(0L,true)}),"toggle select");
    list._GuiInput(new InputEventMouseButton{Position=new(12,10),ButtonIndex=MouseButton.Left,Pressed=true});
    Check(list.GetSelectedItems().SequenceEqual(new[]{1})&&toggled.Last()==(0L,false),"toggle deselect");
    list.Select(6,false);list.EnsureCurrentIsVisible();
    Check(list.GetVScrollBar().Value>0&&list.GetItemAtPosition(new(12,54),true)==6,"scroll maintains row hit geometry");
    list.RemoveItem(0);
    Check(list.GetItemMetadata(0).AsInt32()==101&&list.GetSelectedItems().SequenceEqual(new[]{0,5}),"remove preserves item identity");
    list.Clear();Check(list.ItemCount==0&&!list.GetVScrollBar().Visible,"clear resets list and scroll");
}
Console.WriteLine("PASS list metadata, toggle selection, scrolling, and identity after removal");
using(var optionTree=new SceneTree(_=>null){ViewportSize=new(300,180)})
{
    var panel=new Control();var a1=new OptionButton{Size=new(120,30)};var a2=new OptionButton{Size=new(120,30)};
    panel.AddChild(a1);panel.AddChild(a2);optionTree.Start(panel);
    foreach(var field in new[]{a1,a2}){field.AddItem("one",101);field.AddItem("two",202);}
    int selected=0;a1.ItemSelected+=_=>selected++;
    a1.Select(1);Check(selected==0&&a1.GetSelectedId()==202,"programmatic selection is silent");
    a1.ShowPopup();Check(a1.GetPopup().IsPopupVisible&&optionTree.Root.GetChildCount()==2,"popup mounts above scene at viewport root");
    a2.ShowPopup();Check(!a1.GetPopup().IsPopupVisible&&a2.GetPopup().IsPopupVisible,"only one popup can own the window");
    a2.GetPopup()._Input(new InputEventKey{Pressed=true,Keycode=Key.Escape});
    Check(!a2.GetPopup().IsPopupVisible&&optionTree.Root.GetChildCount()==1,"escape unmounts popup");
    a1.ShowPopup();
    a1.GetPopup()._GuiInput(new InputEventMouseButton{Pressed=true,ButtonIndex=MouseButton.Left,Position=new(12,10)});
    Check(a1.Selected==0&&selected==1&&!a1.GetPopup().IsPopupVisible,"popup pick updates owner once");
    a1.ShowPopup();panel.RemoveChild(a1);
    Check(!a1.GetPopup().IsPopupVisible&&optionTree.Root.GetChildCount()==1,"removing owner closes popup");
}
using(var checksTree=new SceneTree(_=>null){ViewportSize=new(320,200)})
{
    var menuOwner=new MenuButton {Size=new(100,30)};
    checksTree.Start(menuOwner);
    var popup=menuOwner.GetPopup();
    popup.HideOnCheckableItemSelection=false;
    int about=0;long activated=-1;
    popup.AboutToPopup+=()=>{about++;popup.AddCheckItem("force",19);popup.SetItemChecked(0,true);};
    popup.IdPressed+=id=>activated=id;
    menuOwner.EmitDown();menuOwner.EmitUp(true);
    Check(about==1&&popup.IsPopupVisible&&popup.IsItemChecked(0),"popup refreshes checks before opening");
    popup._GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=new(9,10)});
    Check(activated==19&&popup.IsPopupVisible,"checkable menu stays open");
    bool input=false;popup.WindowInput+=_=>{input=true;popup.SetInputAsHandled();};
    checksTree.Root.BeginInput();popup._Input(new InputEventKey{Pressed=true,Keycode=Key.Escape});
    Check(input&&popup.IsPopupVisible,"popup input callback may consume escape");
}
Console.WriteLine("PASS option programmatic selection, modal popup ownership, and cleanup");
{
    var style=new StyleBoxFlat{BorderColor=Colors.Red,BgColor=Colors.Blue,ContentMarginLeft=8};
    style.SetBorderWidthAll(2);style.SetCornerRadiusAll(6);
    var cloned=(StyleBoxFlat)style.Duplicate();cloned.ContentMarginLeft=4;cloned.BorderWidthTop=0;
    Check(style.GetMargin(Side.Left)==8&&style.GetMargin(Side.Top)==2&&cloned.GetMargin(Side.Left)==4&&cloned.GetMargin(Side.Top)==0,
        "style duplicates isolate margins and border state");
    Check(style.GetPieces(new(45,24)).Any(p=>p.Border)&&style.GetPieces(new(45,24)).Any(p=>!p.Border),
        "rounded box produces border and center pieces");
    var outer=new Theme{DefaultFontSize=18};var inner=new Theme();
    outer.SetStylebox("normal","Button",style);
    outer.SetColor("font_color","Button",Colors.Green);
    inner.SetStylebox("focus","Button",new StyleBoxEmpty());
    var branch=new Control{Theme=outer};var nested=new Control{Theme=inner};var widget=new Button();
    branch.AddChild(nested);nested.AddChild(widget);
    Check(widget.GetThemeFontSize("font_size")==18&&widget.GetThemeColor("font_color")==Colors.Green&&
        widget.GetThemeStylebox("normal")==style&&widget.GetThemeStylebox("focus") is StyleBoxEmpty,"nested theme fallback");
    widget.AddThemeStyleboxOverride("normal",cloned);
    Check(widget.GetThemeStylebox("normal")==cloned,"local override wins");
    widget.RemoveThemeStyleboxOverride("normal");
    Check(widget.GetThemeStylebox("normal")==style,"removing local override restores ancestor theme");
}
Console.WriteLine("PASS scoped theme lookup, local precedence, and independent StyleBox duplicates");
using(var tabsTree=new SceneTree(_=>null){ViewportSize=new(320,200)})
{
    var tabs=new TabContainer{Size=new(180,120)};tabsTree.Start(tabs);
    var first=new Control{Name="First"};var second=new Control{Name="Second"};var third=new Control{Name="Third"};
    tabs.AddChild(first);tabs.AddChild(second);tabs.AddChild(third);
    Check(tabs.CurrentTab==0&&first.Visible&&!second.Visible&&!third.Visible,"first page owns visibility");
    var changes=new List<long>();tabs.TabChanged+=changes.Add;
    tabs.SetTabTitle(1,"Settings");tabs.CurrentTab=1;tabs.CurrentTab=1;
    Layout2D.Arrange(tabsTree.Root,new(320,200));
    Check(changes.SequenceEqual(new[]{1L})&&tabs.GetTabTitle(1)=="Settings"&&second.Visible&&!first.Visible&&
        second.Position.Y>0&&second.Size.X==180,"programmatic selection and page geometry");
    tabs.TabsVisible=false;Layout2D.Arrange(tabsTree.Root,new(320,200));
    Check(second.Position.Y==0&&second.Size.Y==120,"hiding headers reclaims body space");
    tabs.RemoveChild(first);
    Check(tabs.CurrentTab==0&&tabs.GetCurrentTabControl()==second&&second.Visible,"removing earlier page preserves active identity");
}
Console.WriteLine("PASS tab page visibility, layout, updates, and selection identity");
{
    var mask=new Bitmap();mask.Create(new(4,2));mask.SetBit(0,0,true);mask.SetBit(3,1,true);
    var button=new TextureButton{Position=new(8,10),Size=new(40,20),TextureClickMask=mask,StretchMode=TextureButton.StretchModeEnum.Scale};
    Check(button.HasPoint(13,14)&&!button.HasPoint(23,14)&&button.HasPoint(43,25),"scaled click mask uses local texel coordinates");
    button.FlipH=true;
    Check(!button.HasPoint(13,14)&&button.HasPoint(43,14),"mirrored click mask");
    mask.SetBit(0,0,false);
    Check(!mask.GetBitv(new(0,0))&&!mask.GetBitv(new(-1,0))&&mask.GetBitv(new(3,1)),"packed mask mutation and bounds");
}
Console.WriteLine("PASS bitmap click mask local coordinates, scaled/flipped bounds and mutation");
using(var modalTree=new SceneTree(_=>null))
{
    var panel=new Control{Name="Panel"};var one=new Button{Name="One"};var two=new Button{Name="Two"};
    var helper=new Node{Name="Helper"};
    panel.AddChild(helper,@internal:Node.InternalMode.Back);panel.AddChild(one);panel.AddChild(two);
    var lifecycle=new List<string>();
    one.Ready+=()=>{Check(one.IsNodeReady(),"ready signal follows state");lifecycle.Add("ready");};
    modalTree.NodeAdded+=n=>{if(n==one){Check(!one.IsNodeReady(),"NodeAdded runs before Ready");lifecycle.Add("added");}};
    modalTree.NodeRemoved+=n=>{if(n==one)lifecycle.Add("removed");};
    modalTree.Start(panel);
    Check(panel.GetChildren().SequenceEqual(new Node[]{one,two})&&panel.Children[^1]==helper&&
        panel.GetNodeOrNull<Node>("Helper")==helper&&panel.GetNodeOrNull<Button>("Helper")==null,"internal child lookup and filtering");
    panel.MoveChild(one,-1);
    Check(one.GetIndex()==1&&panel.Children[^1]==helper&&panel.IsAncestorOf(two),"order only moves inside public children");
    panel.MouseBehaviorRecursive=Control.MouseBehaviorRecursiveEnum.Disabled;
    Check(one.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Ignore,"disabled pointer branch inherits");
    one.MouseBehaviorRecursive=Control.MouseBehaviorRecursiveEnum.Enabled;
    Check(one.GetMouseFilterWithOverride()==Control.MouseFilterEnum.Stop,"enabled nested pointer branch overrides");
    var visibility=new List<bool>();
    one.VisibilityChanged+=()=>visibility.Add(one.IsVisibleInTree());
    panel.Hide();panel.Show();
    Check(visibility.SequenceEqual(new[]{false,true}),"visibility propagates to shown children");
    panel.RemoveChild(one);panel.AddChild(one);
    Check(one.IsNodeReady()&&lifecycle.SequenceEqual(new[]{"added","ready","removed","added"}),"reattach does not repeat Ready");
}
Console.WriteLine("PASS internal children, order, node lifecycle, nested pointer policy and visibility propagation");
{
    var image=new Texture2D("progress-test",120,24);
    var bar=new TextureProgressBar{TextureProgress=image,Value=50};
    Check(bar.DrawList().Single().Rect.Size==new Vector2(60,24),"initial texture progress clipping");
    bar.MaxValue=200;
    Check(bar.DrawList().Single().Rect.Size==new Vector2(30,24),"range change redraws unchanged value");
    bar.FillMode=(int)TextureProgressBar.FillModeEnum.RightToLeft;
    bar.TextureProgressOffset=new(3,4);
    var piece=bar.DrawList().Single();
    Check(piece.Source?.Position==new Vector2(90,0)&&piece.Rect.Position==new Vector2(93,4),"direction and offset use original texels");
    bar.SetValueNoSignal(0);Check(bar.DrawList().Count==0,"silent zero value clears fill");
}
Console.WriteLine("PASS texture progress crop, bounds change, offset and silent clearing");
{
    var texture=new Texture2D("radial-progress",80,48);
    var bar=new TextureProgressBar
    {
        TextureUnder=texture,TextureProgress=texture,TextureOver=texture,
        FillMode=(int)TextureProgressBar.FillModeEnum.Clockwise,Value=25,
        RadialInitialAngle=360,TextureProgressOffset=new(3,2)
    };
    var commands=bar.DrawList();
    var mask=commands[1].TextureMask!;
    Check(commands.Count==3&&commands[0].TextureMask==null&&commands[2].TextureMask==null&&
        commands[1].Rect==new Rect2(3,2,80,48),"radial progress clips only its middle texture");
    Check(mask.Length==4&&mask[0]==new Vector2(.5f,.5f)&&
        mask[1].DistanceSquaredTo(new(.5f,0))<1e-8f&&
        mask[2].DistanceSquaredTo(new(1,0))<1e-8f&&
        mask[3].DistanceSquaredTo(new(1,.5f))<1e-8f,"clockwise quarter fan");
    bar.RadialInitialAngle=-30;
    bar.RadialCenterOffset=new(200,-100);
    Check(bar.RadialInitialAngle==330&&bar.DrawList()[1].TextureMask![0]==new Vector2(1,0),
        "angle wraps and center clips to the texture boundary");
    bar.RadialFillDegrees=500;bar.Value=100;
    Check(bar.RadialFillDegrees==360&&bar.DrawList()[1].TextureMask is null,"full turn becomes the whole texture");
    bar.RadialFillDegrees=-1;
    Check(bar.RadialFillDegrees==0&&bar.DrawList().Count==2,"zero angle leaves background and overlay");
}
Console.WriteLine("PASS radial texture progress fan, properties, layer order, full and empty fills");
{
    var button=new Button{ToggleMode=true};
    button.NotifyMouseOver(true);
    Check(button.GetDrawMode()==BaseButton.DrawMode.Hover,"hovered toggle before pressing");
    button.EmitDown(pointer:true);
    Check(button.GetDrawMode()==BaseButton.DrawMode.Pressed,"pointer down previews press");
    button.NotifyMouseOver(false);
    Check(button.GetDrawMode()==BaseButton.DrawMode.Normal,"drag outside cancels preview");
    button.KeepPressedOutside=true;
    Check(button.GetDrawMode()==BaseButton.DrawMode.Pressed,"explicit keep-outside retains preview");
    button.NotifyMouseOver(true);button.EmitUp(true);
    Check(button.GetDrawMode()==BaseButton.DrawMode.HoverPressed,"toggle stays pressed when released over it");
    button.EmitDown(pointer:true);
    Check(button.GetDrawMode()==BaseButton.DrawMode.Normal,"pressed toggle previews unpress");
    button.EmitUp(true);
    button.Disabled=true;
    Check(button.GetDrawMode()==BaseButton.DrawMode.Disabled,"disabled overrides hover state");
}
Console.WriteLine("PASS pointer capture preview, toggle, drag-out and disabled draw modes");
{
    const string path="res://vision.gdshader";
    var shader=new Shader(path,"abc",["gain"],[.4f]);
    using var shaderTree=new SceneTree(_=>null,loadShader:name=>name==path?shader:null);
    var first=new ShaderMaterial {Shader=GD.Load<Shader>(path)};
    var second=new ShaderMaterial {Shader=shader};
    first.SetShaderParameter("gain",.25f);
    Check(first.GetShaderParameter("gain").AsDouble()==.25f&&second.GetShaderParameter("gain").AsDouble()==.4f&&
        ReferenceEquals(first.Shader,second.Shader)&&GD.Load<Shader>("res://other.gdshader")==null,"named shader identity and isolated materials");
    bool rejected=false;
    try{first.SetShaderParameter("gain","not a number");}
    catch(ArgumentException){rejected=true;}
    Check(rejected,"reject unsupported uniform value type");
    first.Shader=null;
    Check(first.GetShaderParameter("gain").VariantType==Variant.Type.Nil,"clearing material restores default program");
}
Console.WriteLine("PASS named shader identity, typed float uniforms and per-material state");
{
    var typed=new Shader("res://typed.gdshader","typed",["gain"],[.5f],["offset","channels","tint","weights"],
        ["vec2","vec3","color","vec4"],[1,2,0,0,.1f,.2f,.3f,0,0,0,0,1,2,3,4,5]);
    var a=new ShaderMaterial{Shader=typed};var b=new ShaderMaterial{Shader=typed};
    a.SetShaderParameter("offset",new Vector2(-3,19));
    a.SetShaderParameter("channels",new Vector3(1,2,3));
    a.SetShaderParameter("tint",new Color(.5f,.25f,.75f));
    a.SetShaderParameter("weights",new Vector4(5,4,3,2));
    Check(a.VectorValues[..16].SequenceEqual(new float[]{-3,19,0,0,1,2,3,0,.5f,.25f,.75f,1,5,4,3,2})&&
        b.GetShaderParameter("offset").AsVector2()==new Vector2(1,2)&&
        b.GetShaderParameter("weights").AsVector4()==new Vector4(2,3,4,5),"typed uniforms use padded slots and independent defaults");
    var before=a.GetShaderParameter("tint").AsColor();
    try{a.SetShaderParameter("tint",new Vector3(1,2,3));throw new InvalidOperationException("wrong uniform rank accepted");}
    catch(ArgumentException){}
    Check(a.GetShaderParameter("tint").AsColor()==before,"bad uniform assignment is atomic");
    a.Shader=null;a.Shader=typed;
    Check(a.GetShaderParameter("offset").AsVector2()==new Vector2(1,2),"switching shader resets vectors");
}
Console.WriteLine("PASS vec2/vec3/vec4 and source_color defaults, padding and write isolation");
using(var richTree=new SceneTree(_=>null))
{
    var font=new FontFile("font",sz=>(sz*.75f,sz*.25f),(line,sz,width)=>line.Length*sz*.5f);
    richTree.BindProjectFont(font,font);
    var rich=new RichTextLabel {BbcodeEnabled=true,FitContent=true,AutowrapMode=TextServer.AutowrapMode.Off};
    richTree.Start(rich);
    using var image=Image.CreateEmpty(8,12,false,Image.Format.Rgba8);
    using var icon=ImageTexture.CreateFromImage(image);
    icon.TakeOverPath("res://icon.tres");
    rich.Text="[color=#123456]AB[/color][img width=10 height=12]res://icon.tres[/img]\n[lb]C[rb]";
    Check(rich.GetParsedText()=="AB \n[C]"&&rich.GetTotalCharacterCount()==7&&rich.GetLineCount()==2,"BBCode characters and image slot");
    Check(rich.GetContentWidth()==26&&rich.DrawList().Any(r=>r.Texture==icon),"exact layout width and inline image record");
    rich.VisibleCharacters=1;
    Check(rich.DrawList().Single().Text?.Line=="A","scalar character reveal");
    icon.TakeOverPath("res://renamed.tres");
    Check(GD.Load<Texture2D>("res://icon.tres")==null&&GD.Load<Texture2D>("res://renamed.tres")==icon,"managed texture alias moves");
    icon.Dispose();
    Check(GD.Load<Texture2D>("res://renamed.tres")==null,"disposed texture alias invalidated");
    rich.VisibleCharacters=-1;
    rich.Text="甲乙丙丁";rich.Size=new(16,100);rich.AutowrapMode=TextServer.AutowrapMode.WordSmart;
    Check(rich.GetLineCount()==2&&rich.GetLineRange(0)==new Vector2I(0,1)&&rich.GetLineRange(1)==new Vector2I(2,4),"wrapped CJK line ranges");
    rich.SelectionEnabled=true;
    rich._GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Pressed=true,Position=new(0,0)});
    rich._GuiInput(new InputEventMouseMotion{ButtonMask=MouseButtonMask.Left,Position=new(8,18)});
    rich._GuiInput(new InputEventMouseButton{ButtonIndex=MouseButton.Left,Position=new(8,18)});
    Check(rich.GetSelectedText()=="甲乙丙","wrapped selection spans CJK lines");
    rich._GuiInput(new InputEventKey{Keycode=Key.C,Pressed=true,CtrlPressed=true});
    Check(DisplayServer.ClipboardGet()=="甲乙丙","copy selected CJK");
    rich.Text="new text";Check(rich.GetSelectedText()=="","changing content invalidates selection");
}
Console.WriteLine("PASS styled runs, inline images, reveal, resource alias lifetime and wrapped ranges");
using(var progressTree=new SceneTree(_=>null){ViewportSize=new(320,200)})
{
    var strip=new ProgressBar{Size=new(180,16),Indeterminate=true};
    progressTree.Start(strip);
    var frame=new FrameLoop(60);
    frame.Tick(progressTree.Root,state,.2);
    Check(strip.IndeterminateFill()==new Rect2(8,0,32,16),"progress motion and bounded width");
    strip.Visible=false;
    frame.Tick(progressTree.Root,state,.1);
    Check(strip.IndeterminateFill()==new Rect2(8,0,32,16),"hidden progress does not animate");
    strip.Indeterminate=false;strip.Indeterminate=true;
    Check(!strip.IndeterminateFill().HasArea(),"new indeterminate cycle starts empty");
}
Console.WriteLine("PASS indeterminate strip motion, hidden state and reset");
using(var splitTree=new SceneTree(_=>null){ViewportSize=new(320,200)})
{
    var split=new HSplitContainer{Size=new(300,150),SplitOffsets=[220]};
    var left=new Control{CustomMinimumSize=new(210,0)};
    var right=new Control{CustomMinimumSize=new(40,10),SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};
    split.AddChild(left);split.AddChild(right);splitTree.Start(split);
    Layout2D.Arrange(splitTree.Root,splitTree.ViewportSize);
    Check(left.Size.X==220&&right.Position.X==232&&split._HasPoint(new(221,5))&&!split._HasPoint(new(100,5)),"two-pane split and grip hit area");
    split.SetSplitOffset(0,500);Layout2D.Arrange(splitTree.Root,splitTree.ViewportSize);
    Check(right.Size.X==40&&right.Position.X==260,"right pane minimum clamps divider");
    right.Hide();Layout2D.Arrange(splitTree.Root,splitTree.ViewportSize);
    Check(left.Size.X==300&&!split._HasPoint(new(221,5)),"a single visible pane fills the split");
}
Console.WriteLine("PASS split pane minimums, explicit offset and single-pane layout");
using(var editTree=new SceneTree(_=>null))
{
    var edit=new TextEdit{Size=new(180,100)};
    editTree.Start(edit);
    int changed=0,set=0;edit.TextChanged+=()=>changed++;edit.TextSet+=()=>set++;
    edit.Text="甲\r\nÅ😀";
    Check(edit.GetLineCount()==2&&edit.GetLine(1)=="Å😀"&&set==1&&changed==0,"silent programmatic multiline set");
    edit.SetCaretLine(1);edit.SetCaretColumn(3);
    edit.EditKey(new InputEventKey{Keycode=Key.Backspace,Pressed=true});
    edit.EditKey(new InputEventKey{Keycode=Key.Backspace,Pressed=true});
    Check(edit.Text=="甲\n"&&edit.GetCaretColumn()==0&&changed==0,"grapheme deletions and deferred signal");
    editTree.Flush();Check(changed==1,"text changed batches within one frame");
    edit.Select(0,0,1,0);
    edit.EditKey(new InputEventKey{Keycode=Key.C,CtrlPressed=true,Pressed=true});
    Check(DisplayServer.ClipboardGet()=="甲\n","multiline selection copies full contents");
    DisplayServer.ClipboardSet("開戰\n城池");
    edit.EditKey(new InputEventKey{Keycode=Key.V,CtrlPressed=true,Pressed=true});
    Check(edit.Text=="開戰\n城池"&&edit.GetCaretLine()==1&&edit.GetCaretColumn()==2,"clipboard replaces cross-line selection");
    edit.Undo();Check(edit.Text=="甲\n"&&edit.HasSelection(),"undo restores text and caret selection");
    edit.Redo();Check(edit.Text=="開戰\n城池","redo reapplies clipboard edit");
    edit.Editable=false;edit.CommitText("X");Check(edit.Text=="開戰\n城池","read-only text ignores commits");
}
Console.WriteLine("PASS multiline graphemes, edit coalescing, clipboard, selection and undo/redo");
using(var rosterTree=new SceneTree(_=>null){ViewportSize=new(320,200)})
{
    var tree=new Tree{Columns=3,HideRoot=true,ColumnTitlesVisible=true,Size=new(210,82),SelectMode=Tree.SelectModeEnum.Row};
    rosterTree.Start(tree);var rootItem=tree.CreateItem();var group=tree.CreateItem(rootItem);group.SetText(0,"軍團");
    var leaf=tree.CreateItem(group);leaf.SetText(0,"武將");leaf.SetMetadata(0,123);leaf.SetTooltipText(0,"武將 [123]");
    var next=tree.CreateItem(rootItem);next.SetText(0,"其他");
    int rows=0;tree.ItemSelected+=()=>rows++;
    leaf.Select(0);leaf.Select(1);
    Check(tree.GetSelected()==leaf&&leaf.IsSelected(1)&&rows==1&&leaf.GetParent()==group&&leaf.GetMetadata(0).AsInt32()==123,"row and identity");
    Check(tree.GetItemAreaRect(leaf).HasArea(),"open branch has layout");
    group.Collapsed=true;Check(!tree.GetItemAreaRect(leaf).HasArea(),"collapsed branch has no layout or pick area");
    group.Visible=false;Check(!tree.GetItemAreaRect(group).HasArea()&&tree.GetItemAreaRect(next).HasArea(),"filter visibility moves rows");
    tree.SelectMode=Tree.SelectModeEnum.Single;leaf.SetSelectable(0,false);int cells=0;tree.CellSelected+=()=>cells++;
    leaf.Select(0);leaf.Select(2);Check(tree.GetSelectedColumn()==2&&cells==1,"cell activation skips disabled cell");
    tree.Clear();Check(!GodotObject.IsInstanceValid(leaf)&&tree.GetRoot()==null&&tree.GetSelected()==null,"clear invalidates item handles");
}
Console.WriteLine("PASS tree metadata, row and cell selection, collapse, filter and clear");
using(var dragTree=new SceneTree(_=>null))
{
    var probe=new DragSourceProbe();dragTree.Start(probe);
    Check(!dragTree.Root.BeginGuiDrag(probe,new(2,3),out var preview)&&preview==null&&probe.Preview!.IsFreed,"rejected payload disposes pending preview");
    probe.Offer=true;
    Check(dragTree.Root.BeginGuiDrag(probe,new(2,3),out preview)&&preview==probe.Preview&&!preview!.IsInsideTree(),"accepted payload transfers preview ownership");
    var data=dragTree.Root.GuiGetDragData().AsGodotDictionary();
    Check(data["source"].AsGodotObject()==probe&&data["id"].AsInt32()==120&&dragTree.Root.GuiIsDragging(),"typed local drag payload");
    preview!.Free();dragTree.Root.EndGuiDrag();Check(!dragTree.Root.GuiIsDragging(),"drag end clears viewport payload");
    var stroke=probe.DrawList().Single();
    Check(stroke.Rect.Size==new Vector2(5,2)&&stroke.LocalTransform is {} transform&&transform*new Vector2(5,0)==new Vector2(5,7),"oriented line records exact geometry");
}
Console.WriteLine("PASS drag payload lifecycle and oriented insertion stroke geometry");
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
using(var dialogTree=new SceneTree(_=>null){ViewportSize=new(640,360)})
{
    var owner=new Control();var back=new Button();owner.AddChild(back);dialogTree.Start(owner);
    var dialog=new ConfirmationDialog {DialogHideOnOk=false,DialogText="Confirm"};
    owner.AddChild(dialog);
    Check(!dialog.Visible&&!dialog.GetOkButton().IsVisibleInTree(),"unshown dialog controls hidden");
    int confirmed=0,canceled=0;dialog.Confirmed+=()=>confirmed++;dialog.Canceled+=()=>canceled++;
    dialog.PopupCentered(new(240,140));
    Check(dialog.Visible&&dialog.GetOkButton().IsVisibleInTree()&&!dialogTree.AllowsModalInput(back),"embedded modal isolates background");
    dialog.GetOkButton().Press();
    Check(confirmed==1&&dialog.Visible,"hold modal on confirm");
    dialog.GetCancelButton().Press();dialogTree.Flush();
    Check(canceled==1&&!dialog.Visible&&dialogTree.AllowsModalInput(back),"cancel hides and restores modal domain");
}
Console.WriteLine("PASS dialog visibility, modal isolation and hide-on-ok policy");
var launchPack=Path.Combine(Path.GetTempPath(),"slim pack","fixture");
ProjectSettings.ConfigurePaths(launchPack,"custom/project");
Check(ProjectSettings.GlobalizePath("res://")==launchPack&&
    ProjectSettings.GlobalizePath("res://a/../asset")==Path.Combine(launchPack,"asset")&&
    ProjectSettings.GlobalizePath("file.txt")=="file.txt","project path mapping");
Check(Path.GetRelativePath(ProjectSettings.GlobalizePath("user://"),
    ProjectSettings.GlobalizePath("user://save/checkpoint"))==Path.Combine("save","checkpoint"),"user path mapping");
foreach(var bad in new[]{"res://../secret","res:///outside","res://C:/outside","user://..","user://..\\outside"})
{
    bool rejected=false;
    try { _=ProjectSettings.GlobalizePath(bad); }
    catch(ArgumentException) { rejected=true; }
    Check(rejected,$"reject cross-root path {bad}");
}
ProjectSettings.ConfigurePaths(launchPack,null);
Check(Path.GetFileName(ProjectSettings.GlobalizePath("user://"))=="NetDot2D","omitted user path resets default");
using(var tree=new SceneTree(_=>null))
{
    var dialogOwner=new Node();tree.Start(dialogOwner);
    var picker=new FileDialog{Access=FileDialog.AccessEnum.Filesystem,FileMode=FileDialog.FileModeEnum.OpenFiles,
        UseNativeDialog=true,Filters=["*.png,*.jpg; 图片"]};
    FileDialogRequest? captured=null;
    Action<FileDialogResult>? complete=null;
    int opens=0,cancels=0;
    tree.ShowNativeFileDialog=(req,callback)=>{opens++;captured=req;complete=callback;return true;};
    picker.Canceled+=()=>cancels++;
    string[] files=[];
    picker.FilesSelected+=p=>files=p;
    dialogOwner.AddChild(picker);
    picker.PopupCentered();picker.PopupCentered();
    Check(opens==1&&captured is {Multiple:true,ChooseDirectory:false}&&captured.Filters.Single()==("图片","png;jpg"),"dialog request and deduplication");
    var late=complete!;
    dialogOwner.RemoveChild(picker);dialogOwner.AddChild(picker);picker.PopupCentered();
    late(new(["stale.png"]));
    Check(files.Length==0&&opens==2,"ignore dialog completion after detach/reattach");
    complete!(new(["甲.png","乙.jpg"]));
    Check(files.SequenceEqual(new[]{"甲.png","乙.jpg"}),"ordered multiselect");
    picker.PopupCentered();complete!(new([]));
    Check(cancels==1,"cancel signal");
}
Console.WriteLine("PASS native file dialog filters, stale callback isolation and cancellation");
Console.WriteLine("PASS pack and user filesystem roots, separator and traversal boundaries");
static void Near(Vector2 actual,Vector2 expected,string what)=>
    Check(MathF.Abs(actual.X-expected.X)<.0001f&&MathF.Abs(actual.Y-expected.Y)<.0001f,what);
static void Check(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
sealed class ThemedProbe:Button;
sealed class Probe:Node
{
    public int ProcessDown,ProcessUp,FixedDown,FixedUp,FixedSteps,Frames,FireTap,FixedFireTap;
    public override void _Process(double delta)
    {
        if(Engine.IsInPhysicsFrame())throw new InvalidOperationException("process in physics");
        Frames++;
        if(Input.IsActionJustPressed("go"))ProcessDown++;
        if(Input.IsActionJustReleased("go"))ProcessUp++;
        if(Input.IsActionJustPressed("fire")&&Input.IsActionJustReleased("fire"))FireTap++;
    }
    public override void _PhysicsProcess(double delta)
    {
        if(!Engine.IsInPhysicsFrame()||Math.Abs(delta-1.0/60)>1e-10)throw new InvalidOperationException("fixed delta");
        FixedSteps++;
        if(Input.IsActionJustPressed("fire")&&Input.IsActionJustReleased("fire"))FixedFireTap++;
        if(Input.IsActionJustPressed("go"))FixedDown++;
        if(Input.IsActionJustReleased("go"))FixedUp++;
    }
}

sealed class RedrawProbe:Node2D
{
    public int Draws;
    public override void _Draw(){Draws++;DrawRect(new(3,4,5,6),Colors.White);}
}

sealed class NotificationProbe(Action<int> note):Node
{
    public override void _Notification(int what)=>note(what);
}

sealed class ManagedStyleProbe(Texture2D texture):StyleBox
{
    public Rid Saved {get;private set;}
    public override void _Draw(Rid canvas,Rect2 rect)
    {Saved=canvas;texture.DrawRectRegion(canvas,rect,new Rect2(Vector2.Zero,texture.GetSize()));}
}

sealed class DragSourceProbe:Control
{
    public bool Offer;
    public Control? Preview;
    public override Variant _GetDragData(Vector2 atPosition)
    {
        Preview=new Control();SetDragPreview(Preview);
        if(!Offer)return default;
        return new Godot.Collections.Dictionary {["source"]=this,["id"]=120};
    }
    public override void _Draw()=>DrawLine(new(2,3),new(5,7),Colors.White,2);
}

sealed class ProcessOrderProbe(string label,List<string> order):Node
{
    public override void _Process(double delta)=>order.Add(label);
}
