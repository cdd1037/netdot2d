using Godot;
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
    scroll.ScrollVertical=int.MaxValue;Check(scroll.ScrollVertical==90,"vertical scroll clamps to content");
}
Console.WriteLine("PASS hidden scrollbar, bounds clamping and nested input/render clip");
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
Check(Path.GetFileName(ProjectSettings.GlobalizePath("user://"))=="Slim2D","omitted user path resets default");
Console.WriteLine("PASS pack and user filesystem roots, separator and traversal boundaries");
static void Near(Vector2 actual,Vector2 expected,string what)=>
    Check(MathF.Abs(actual.X-expected.X)<.0001f&&MathF.Abs(actual.Y-expected.Y)<.0001f,what);
static void Check(bool ok,string what){if(!ok)throw new InvalidOperationException(what);}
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
