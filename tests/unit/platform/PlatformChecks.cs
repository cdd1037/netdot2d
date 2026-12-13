using NetDot2D.Pack;
using Godot;
using NetDot2D.Runtime;

internal static partial class UnitChecks
{
    private static void EmbeddedWindowFocusSignals()
    {
        using var tree=new SceneTree(_=>null);
        var root=new Control();
        var first=new Window{Visible=false};
        var second=new Window{Visible=false};
        var events=new List<string>();
        first.FocusEntered+=()=>{Check(first.HasFocus(),"first focus is set before the signal");events.Add("first+");};
        first.FocusExited+=()=>{Check(!first.HasFocus(),"first focus is cleared before the signal");events.Add("first-");};
        second.FocusEntered+=()=>events.Add("second+");
        second.FocusExited+=()=>events.Add("second-");
        root.AddChild(first);root.AddChild(second);tree.Start(root);
        first.Show();first.Raise();second.Show();second.Hide();
        Check(events.SequenceEqual(new[]{"first+","first-","second+","second-","first+"}),
            "embedded focus is reported once, and hiding a window restores previous focus");
        events.Clear();
        second.FocusEntered+=()=>second.Hide();
        second.Show();
        Check(events.SequenceEqual(new[]{"first-","second+","second-","first+"})&&first.HasFocus()&&!second.Visible,
            "focus remains coherent when a signal handler hides the incoming window");
        Console.WriteLine("PASS embedded focus signals and reentrant focus restoration");
    }

    private static void EmbeddedMenuWindowFocusSignals()
    {
        using var tree=new SceneTree(_=>null){ViewportSize=new(320,220)};
        var root=new Control();
        var window=new Window{Size=new(240,160),Visible=false};
        var log=new List<string>();
        root.AddChild(new NotificationProbe(what=>
        {
            if(what is Node.NotificationApplicationFocusIn or Node.NotificationApplicationFocusOut)
                log.Add("app:"+what);
            if(what is Node.NotificationWMWindowFocusIn or Node.NotificationWMWindowFocusOut)
                log.Add("root:"+what);
        }));
        root.AddChild(window);
        var file=new MenuButton {Text="File",Size=new(64,24)};
        var edit=new MenuButton {Text="Edit",Position=new(70,0),Size=new(64,24)};
        window.AddChild(file);window.AddChild(edit);
        var first=file.GetPopup();var second=edit.GetPopup();
        first.AddItem("Open");second.AddItem("Cut");
        tree.Start(root);window.Show();
        window.AddChild(new NotificationProbe(what=>
        {
            if(what==Node.NotificationWMWindowFocusIn)log.Add("in");
            if(what==Node.NotificationWMWindowFocusOut)log.Add("out");
        }));
        window.FocusEntered+=()=>Check(window.HasFocus(),"owner reports focus when the menu returns it");
        window.FocusExited+=()=>Check(!window.HasFocus(),"owner reports no focus while the menu takes it");
        first.VisibilityChanged+=()=>log.Add(first.Visible?"file open":"file close");
        second.VisibilityChanged+=()=>log.Add(second.Visible?"edit open":"edit close");
        file.ShowPopup();edit.ShowPopup();second.Hide();
        Check(log.SequenceEqual(new[]{"out","file open","in","file close","out","edit open","in","edit close"}),
            "opening, switching, and closing embedded menus notify only their owner before visibility changes");
        Console.WriteLine("PASS embedded menu returns window focus before its visibility changes");
    }

    private static void WindowPushedInputAndResize()
    {
        using var tree=new SceneTree(_=>null){ViewportSize=new(640,480)};
        var scene=new Control();
        var window=new Window{Size=new(180,120),Position=new(30,40),MinSize=new(80,60)};
        var popup=new PopupPanel();
        scene.AddChild(window);scene.AddChild(popup);tree.Start(scene);
        int pushes=0;
        tree.ViewportInputPushed=(target,input,local)=>
        {
            Check(target==tree.Root&&local&&input is InputEventMouseMotion {WindowId:3,Position:{X:10,Y:20}},
                "pushed event retains window ID and explicit local coordinates");
            pushes++;
        };
        using(var move=new InputEventMouseMotion {WindowId=3,Position=new(10,20)})tree.Root.PushInput(move,true);
        Check(pushes==1,"viewport push reaches the input host");
        popup.PopupOnParent(new(20,30,100,90));
        Check(popup.Visible&&popup.Position==new Vector2I(20,30)&&popup.Size==new Vector2I(100,90),
            "popup uses parent canvas coordinates");
        popup.Hide();
        tree.Root.MousePosition=new(30,40);
        window.StartResize(DisplayServer.WindowResizeEdge.TopLeft);
        Check(tree.ResizingEmbeddedWindow==window,"embedded resize captures pointer beyond previous bounds");
        tree.Root.MousePosition=new(400,400);
        window.DispatchWindowInput(new InputEventMouseMotion {ButtonMask=MouseButtonMask.Left});
        Check(window.Size==new Vector2I(80,60)&&window.Position==new Vector2I(130,100),
            "top-left resize enforces minimum size and anchors the opposite corner");
        window.DispatchWindowInput(new InputEventMouseButton {ButtonIndex=MouseButton.Left});
        Check(tree.ResizingEmbeddedWindow is null,"left release ends resize capture");
        window.Unresizable=true;
        window.StartResize(DisplayServer.WindowResizeEdge.BottomRight);
        Check(tree.ResizingEmbeddedWindow is null,"unresizable window cannot begin resize");
        Console.WriteLine("PASS viewport input hook, parent-relative popup and embedded resize bounds");
    }

    private static void WindowCoordinates()
    {
        var pixel=CanvasSurface.Fit(CanvasAspect.Keep,96,64,265,175,true);
        Check(pixel is {X:37,Y:24,Width:192,Height:128,ScaleX:2,ScaleY:2},"integer mode centers the clipped viewport at 2x");
        Near(pixel.ToLogical(new(41,28)),new(2,2),"pointer subtracts integer letterbox and scales");
        var small=CanvasSurface.Fit(CanvasAspect.Keep,96,64,80,48,true);
        Check(small is {X:0,Y:0,Width:96,Height:64,ScaleX:1,ScaleY:1},"integer mode crops at top-left below 1x");
        var scaled=CanvasSurface.FromProject(new(CanvasAspect.Keep,true,2.5f),96,64,265,175);
        Check(scaled.LogicalSize==new Vector2(48,32)&&scaled.ScaleX==4,"integer factor rounds down then adjusts logical size");
        {
            var before=CanvasSurface.Fit(CanvasAspect.Keep,320,200,352,200);
            var after=CanvasSurface.Fit(CanvasAspect.Keep,320,200,704,400);
            var oldPixels=WindowPixels.Measure(352,200,352,200);
            var newPixels=WindowPixels.Measure(704,400,352,200);
            var pointer=new Vector2(284,44);
            Near(before.ToLogical(oldPixels.ToPixels(pointer)),new(268,44),"letterbox hit at 1x");
            Near(after.ToLogical(newPixels.ToPixels(pointer)),new(268,44),"stationary pointer hit after 2x DPI");
            Near(newPixels.ToPoints(after.Transform*new Vector2(268,44)),pointer,"IME and window coordinates invert draw position");
            var scaleOnly=WindowPixels.Measure(704,400,528,320);
            Near(after.ToLogical(scaleOnly.ToPixels(new(426,70.4f))),new(268,44),"nonuniform point scale with unchanged framebuffer");
            var odd=CanvasSurface.Fit(CanvasAspect.Keep,320,200,705,400);
            Near(odd.ToLogical(new(32,88)),new(-.5f,44),"last pixel of odd letterbox remains outside");
            Near(odd.ToLogical(new(33,88)),new(0,44),"first viewport pixel at odd letterbox edge");
        }
        var wide=CanvasSurface.Fit(CanvasAspect.KeepHeight,320,200,640,240);
        var wideBars=CanvasSurface.Fit(CanvasAspect.KeepWidth,320,200,640,240);
        var tall=CanvasSurface.Fit(CanvasAspect.KeepWidth,320,200,480,480);
        var tallBars=CanvasSurface.Fit(CanvasAspect.KeepHeight,320,200,480,480);
        Check(wide is { Width:640,Height:240,LogicalSize:{X:533,Y:200},X:0}
            &&wideBars is { Width:384,Height:240,LogicalSize:{X:320,Y:200},X:128 },
            "keep-height expands only the width; keep-width pillarboxes a wide window");
        Check(tall is { Width:480,Height:480,LogicalSize:{X:320,Y:320},Y:0 }
            &&tallBars is { Width:480,Height:300,LogicalSize:{X:320,Y:200},Y:90 },
            "keep-width expands only the height; keep-height letterboxes a tall window");
        Console.WriteLine("PASS window points, fractional DPI, stationary cursor and odd letterbox edges");
    }

    private static void NativeChildCanvasLayout()
    {
        using var scene=new SceneTree(_=>null);
        scene.ViewportSize=new(1000,760);
        var native=new Window{ForceNative=true,Size=new(825,855),
            ContentScaleMode=Window.ContentScaleModeEnum.CanvasItems,ContentScaleSize=new(550,570)};
        var full=new Control();var close=new Button{CustomMinimumSize=new(38,24)};
        var popup=new PopupPanel();var dialog=new AcceptDialog();
        native.AddChild(full);native.AddChild(close);native.AddChild(popup);native.AddChild(dialog);
        scene.Start(native);
        native.NativeCanvasSize=CanvasSurface.Fit(CanvasAspect.Ignore,550,570,825,855).LogicalSize;
        full.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        close.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        Near(full.Size,new(550,570),"immediate native canvas anchor");
        Near(close.Position,new(512,0),"immediate top-right position");
        Layout2D.Arrange(scene.Root,scene.ViewportSize);
        Near(full.Size,new(550,570),"scaled native canvas layout");
        Near(close.Position,new(512,0),"top-right remains inside scaled window");
        Check(native.Size==new Vector2I(825,855)&&!native.GetVisibleRect().HasPoint(new(550,0)),
            "physical window size remains distinct from viewport hit bounds");
        popup.Popup(new(543,563,80,40));
        Check(popup.Position==new Vector2I(470,530),"native popup clamps in its host canvas");
        popup.Hide();
        dialog.PopupCentered(new(220,100));
        Check(dialog.Position==new Vector2I(165,221),"native dialog centers in its host canvas");
        dialog.Hide();
        native.NativeCanvasSize=new(600,450);
        Layout2D.Arrange(scene.Root,scene.ViewportSize);
        Near(full.Size,new(600,450),"native canvas uses recomputed logical extent, not preferred scale size");
        Near(close.Position,new(562,0),"top-right follows recomputed logical extent");
        Console.WriteLine("PASS native child anchors, hit bounds and popup layout use logical canvas dimensions");
    }

    private static void InputEdges(ActionState state)
    {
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

        var desktop=new ActionState([new("ctrl_k",.3f,[new(0,(int)Key.K,2)]),
            new("ui_right",.25f,[new(0,(int)Key.D)]),new("ui_cancel",.5f,[])]);
        Input.UseState(desktop);
        var enter=new InputEventKey{Keycode=Key.Enter,Pressed=true};
        desktop.Key((int)Key.Enter,0,true);
        Check(InputMap.HasAction("ui_accept")&&enter.IsActionPressed("ui_accept",exactMatch:true)&&
              Input.IsActionPressed("ui_accept",true)&&Input.IsActionJustPressed("ui_accept",true),"built-in action uses the same map for polling and events");
        var right=new InputEventKey{Keycode=Key.Right,Pressed=true};
        var d=new InputEventKey{Keycode=Key.D,Pressed=true};
        var esc=new InputEventKey{Keycode=Key.Escape,Pressed=true};
        desktop.Key((int)Key.Right,0,true);desktop.Key((int)Key.Escape,0,true);
        Check(!right.IsActionPressed("ui_right")&&!Input.IsActionPressed("ui_right")&&
              !esc.IsActionPressed("ui_cancel")&&!Input.IsActionPressed("ui_cancel"),"explicit project bindings replace defaults including empty events");
        desktop.Key((int)Key.D,0,true);
        Check(d.IsActionPressed("ui_right")&&Input.IsActionPressed("ui_right")&&InputMap.ActionGetDeadzone("ui_right")==.25f,"remap shared by InputMap, event and polling");

        var modified=new InputEventKey{Keycode=Key.K,Pressed=true,CtrlPressed=true,ShiftPressed=true};
        desktop.SetModifiers(3);desktop.Key((int)Key.K,0,true);
        Check(modified.IsActionPressed("ctrl_k")&&!modified.IsActionPressed("ctrl_k",exactMatch:true)&&
              Input.IsActionPressed("ctrl_k")&&!Input.IsActionPressed("ctrl_k",true)&&
              Input.IsActionJustPressed("ctrl_k")&&!Input.IsActionJustPressed("ctrl_k",true)&&
              Input.GetActionStrength("ctrl_k",true)==0&&Input.GetActionRawStrength("ctrl_k",true)==0,"extra modifiers affect all exact queries");
        desktop.Key((int)Key.K,0,false);
        Check(Input.IsActionJustReleased("ctrl_k")&&!Input.IsActionJustReleased("ctrl_k",true),"inexact release is distinguishable");
        foreach(bool physics in new[]{false,true}){desktop.Enter(physics);desktop.Leave();}
        desktop.SetModifiers(2);desktop.Key((int)Key.K,0,true);
        Check(Input.IsActionPressed("ctrl_k",true)&&Input.IsActionJustPressed("ctrl_k",true)&&
              Input.GetActionStrength("ctrl_k",true)==1&&Input.GetActionRawStrength("ctrl_k",true)==1,"matching modifiers are exact");
        desktop.Enter(false);desktop.Leave();
        desktop.Enter(true);
        Check(Input.IsActionJustPressed("ctrl_k",true),"exactness is preserved for pending physics input");
        desktop.Leave();
        desktop.Key((int)Key.K,0,false);
        Check(Input.IsActionJustReleased("ctrl_k",true)&&!Input.IsActionPressed("ctrl_k",true),"exact release is observable after key-up");
        Input.UseState(state);
        Console.WriteLine("PASS shared built-in/remapped actions, exact strengths and frame/physics edges");
    }

    private static void WindowNotifications()
    {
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
        using(var windowTree=new SceneTree(_=>null))
        {
            var branch=new Node();windowTree.Start(branch);
            var outside=new Control();branch.AddChild(outside);
            var popup=new Window {Visible=false,Exclusive=true,MinSize=new(40,30)};
            popup.Size=new(20,10);
            Check(popup.Size==new Vector2I(40,30),"minimum clamps logical embedded size");
            branch.AddChild(popup);
            var contents=new Control();popup.AddChild(contents);
            popup.Show();
            Check(windowTree.AllowsModalInput(contents)&&!windowTree.AllowsModalInput(outside),"exclusive embedded window scopes input");
            int close=0;popup.CloseRequested+=()=>close++;
            Check(popup.EmitSignal(Window.SignalName.CloseRequested)==Error.Ok&&close==1,"explicit close-request signal");
            popup.Hide();
            Check(windowTree.AllowsModalInput(outside),"hiding exclusive window restores input");
            var migratable=new Window {Visible=false};
            branch.AddChild(migratable);
            Check(migratable.IsEmbedded(),"hidden child starts embedded");
            migratable.ForceNative=true;
            Check(!migratable.IsEmbedded()&&migratable.GetChildCount()==0,"hidden empty window can switch to native");
            migratable.ForceNative=false;
            Check(migratable.IsEmbedded(),"hidden empty child can switch back to embedded");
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
            var childWindow=new Window {Visible=false,ForceNative=true};
            var nestedWindow=new Window {Visible=false,ForceNative=true};
            parent.AddChild(childWindow);
            childWindow.AddChild(new NotificationProbe(what=>log.Add("window:"+what)));
            childWindow.AddChild(nestedWindow);
            nestedWindow.AddChild(new NotificationProbe(what=>log.Add("nested:"+what)));
            log.Clear();
            focusTree.Root.NotifyFocus(false);
            childWindow.NotifyFocus(true);
            Check(log.SequenceEqual(new[]{"parent:1005","child:1005","window:1004"}),
                "window focus notifies only the affected window subtree, excluding nested windows");
            log.Clear();
            focusTree.NotifyApplicationFocus(false);
            Check(log.SequenceEqual(new[]{"parent:2017","child:2017","window:2017","nested:2017"}),
                "application focus still reaches nodes in every window");
        }
        Console.WriteLine("PASS application focus notification order and detachment");
    }
}
