using Godot;

internal static partial class UnitChecks
{
    private static void SubViewportContainerUpdates()
    {
        using var tree=new SceneTree(_=>null);
        var root=new Control();
        var container=new SubViewportContainer();
        var view=new SubViewport {RenderTargetUpdateMode=SubViewport.UpdateMode.Once};
        container.AddChild(view);root.AddChild(container);
        tree.Start(root);
        Check(view.RenderTargetUpdateMode==SubViewport.UpdateMode.Always,"visible container switches its existing viewport to Always on entry");
        root.Hide();
        Check(view.RenderTargetUpdateMode==SubViewport.UpdateMode.Disabled,"hiding an ancestor pauses the container's viewport");
        root.Show();
        Check(view.RenderTargetUpdateMode==SubViewport.UpdateMode.Always,"showing an ancestor resumes the container's viewport");

        // Godot applies this policy at entry and visibility changes, not
        // continuously. A child added afterward can retain a script override.
        var lateContainer=new SubViewportContainer();
        root.AddChild(lateContainer);
        var late=new SubViewport {RenderTargetUpdateMode=SubViewport.UpdateMode.Once};
        lateContainer.AddChild(late);
        Check(late.RenderTargetUpdateMode==SubViewport.UpdateMode.Once,"late child retains explicitly selected Once");
        lateContainer.Hide();
        Check(late.RenderTargetUpdateMode==SubViewport.UpdateMode.Disabled,"hiding also suspends a late child");
        lateContainer.Show();
        late.RenderTargetUpdateMode=SubViewport.UpdateMode.Once;
        Check(late.RenderTargetUpdateMode==SubViewport.UpdateMode.Once,"script can override a visible container between visibility changes");
        Console.WriteLine("PASS SubViewportContainer entry, visibility transitions and explicit update mode");
    }

    private static void ScenePathUsesResourceCache()
    {
        const string path="res://regular.tscn",alias="res://alias.tscn",missing="res://missing.tscn";
        using var original=new PackedScene(()=>new Node{Name="Original"});
        using var replacement=new PackedScene(()=>new Node{Name="Replacement"});
        using var wrongType=new Resource();
        using var tree=new SceneTree(name=>name==path?original:null);
        tree.Start(new Node{Name="Start"});
        int changes=0;
        tree.SceneChanged+=()=>changes++;

        void Switch(string name,string expected)
        {
            int before=changes;
            Check(tree.ChangeSceneToFile(name)==Error.Ok&&tree.CurrentScene is null&&changes==before,
                "scene path resolves without changing deferred switching");
            tree.Flush();
            Check(tree.CurrentScene?.Name==expected&&changes==before+1,"scene switch instantiates the resolved resource");
        }

        Switch(path,"Original");
        replacement.TakeOverPath(path);
        Check(GD.Load<PackedScene>(path)==replacement,"replacement owns the packed path");
        Switch(path,"Replacement");
        replacement.TakeOverPath(alias);
        Switch(alias,"Replacement");
        wrongType.TakeOverPath(path);
        var current=tree.CurrentScene!;
        foreach(string rejected in new[]{path,missing,"not-a-resource-path"})
        {
            Check(tree.ChangeSceneToFile(rejected)==Error.CantOpen,"wrong-type or missing path must not switch");
            tree.Flush();
            Check(tree.CurrentScene==current&&current.Parent==tree.Root&&changes==3,
                "failed scene load leaves the current scene attached");
        }

        using var other=new SceneTree(name=>name==path?original:null);
        Check(GD.Load<PackedScene>(path)==original&&tree.ChangeSceneToFile(path)==Error.CantOpen,
            "scene switching uses the receiver's cache, not the active tree's");
        Console.WriteLine("PASS scene switching honors resource paths and cache aliases");
    }

    private static void NodePathLookup()
    {
        using var tree=new SceneTree(_=>null);
        var root=new Node();
        var branch=new Node{Name="Branch"};
        var peer=new Node{Name="Peer"};
        var leaf=new Node2D{Name="武将",UniqueNameInOwner=true};
        var duplicate=new Node{Name="Duplicate"};
        root.AddChild(branch);root.AddChild(peer);branch.AddChild(leaf);
        branch.AddChild(duplicate);duplicate.Name=leaf.Name;
        peer.Owner=root;leaf.Owner=root;
        tree.Start(root);

        NodePath cached=new("Branch/武将");
        Check(root.GetNode<Node2D>(cached)==leaf&&leaf.GetNode<Node>("./../..")==root,
            "cached relative path, ordinal Unicode and dot segments");
        Check(root.GetNode<Node2D>("%武将")==leaf&&peer.GetNode<Node2D>("%武将")==leaf,
            "unique name under the owner and through owner fallback");
        Check(root.GetNodeOrNull<Node>("branch/武将") is null&&root.GetNodeOrNull<Node>("Branch//武将") is null&&
            root.GetNodeOrNull<Node>("Branch/武将/") is null&&root.GetNodeOrNull<Node>("") is null,
            "missing and empty path segments keep existing lookup behavior");
        Check(root.GetNodeOrNull<Control>(cached) is null,"GetNodeOrNull preserves type checking");
        bool missingThrew=false;
        try{root.GetNode<Node>("Branch/Missing");}catch(KeyNotFoundException){missingThrew=true;}
        Check(missingThrew,"GetNode throws for missing paths");

        branch.MoveChild(duplicate,0);
        Check(root.GetNode<Node>(cached)==leaf&&duplicate.Name=="武将2"&&branch.GetNode<Node>("武将2")==duplicate,
            "attached rename keeps the path unique across reordering");
        duplicate.Name="Renamed";
        Check(root.GetNode<Node>(cached)==leaf&&branch.GetNode<Node>("Renamed")==duplicate,"lookup sees renames");
        duplicate.Reparent(peer);
        Check(branch.GetNodeOrNull<Node>("Renamed") is null&&root.GetNode<Node>("Peer/Renamed")==duplicate,
            "lookup follows reparenting immediately");
        peer.RemoveChild(duplicate);
        Check(peer.GetNodeOrNull<Node>("Renamed") is null,"lookup sees child removal");
        duplicate.Free();

        bool LookupsMatch()=>root.GetNode<Node2D>(cached)==leaf&&
            root.GetNode<Node2D>("Branch/武将")==leaf&&peer.GetNode<Node2D>("%武将")==leaf&&
            root.GetNodeOrNull<Node>("Branch/Missing") is null;
        for(int i=0;i<2000;i++)Check(LookupsMatch(),"warm node lookup");
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<4000;i++)Check(LookupsMatch(),"allocation check node lookup");
        Check(GC.GetAllocatedBytesForCurrentThread()==before,"relative, unique and missing node paths allocate nothing");
        Console.WriteLine("PASS allocation-free node paths, owner lookup and tree edits");
    }

    private static void WideChildNameIndex()
    {
        using var tree=new SceneTree(_=>null);
        var root=new Node{Name="Root"};
        var front=new Node{Name="Front"};
        var back=new Node{Name="Back"};
        root.AddChild(front,@internal:Node.InternalMode.Front);
        root.AddChild(back,@internal:Node.InternalMode.Back);
        for(int i=0;i<40;i++)root.AddChild(new Node{Name=$"Cell{i}"});
        tree.Start(root);
        var first=root.GetNode("Cell0");
        var last=root.GetNode("Cell39");
        Check(front.GetIndex()==0&&back.GetIndex()==0&&back.GetIndex(true)==41&&last.GetIndex()==39,
            "wide add preserves front/public/back partitions and indices");
        last.Name="Cell0";
        Check(root.GetNode("Cell0")==first&&root.GetNode("Cell39")==last,
            "readable rename can keep its existing name when it is the first available suffix");
        last.Name="Cell99";
        Check(root.GetNode("Cell99")==last&&!root.HasNode("Cell39"),"renaming updates the wide name index");
        root.MoveChild(last,0);
        Check(root.GetNode("Cell0")==first&&last.GetIndex()==0,"reordering does not change a name lookup");
        root.RemoveChild(last);
        Check(!root.HasNode("Cell99"),"removing a sibling removes its indexed name");
        var peer=new Node{Name="Peer"};root.AddChild(peer);
        last.Name="Cell0";peer.AddChild(last);first.Reparent(peer);
        Check(!root.HasNode("Cell0")&&peer.GetNode("Cell0")==last&&
            first.Name.StartsWith("@Node@",StringComparison.Ordinal)&&peer.GetNode(first.Name)==first,
            "reparenting drops the old name and applies the target parent's automatic collision rules");
        root.AddChild(new Node{Name="Cell0"});
        Check(root.HasNode("Cell0")&&root.GetChild(-1,true)==back,"vacant names can be reused");
        for(int i=0;i<2000;i++)Check(root.HasNode("Cell20")&&!root.HasNode("Cell39"),"wide index lookup warm-up");
        long bytes=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<4000;i++)Check(root.HasNode("Cell20")&&!root.HasNode("Cell39"),"wide index lookup");
        Check(GC.GetAllocatedBytesForCurrentThread()==bytes,"span lookup in the wide name index allocates nothing");
        var batch=new Node();
        const int count=8000;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<count;i++)batch.AddChild(new Node2D());
        clock.Stop();
        var assigned=batch.GetChildren().Select(child=>child.Name).ToArray();
        Check(assigned.Distinct(StringComparer.Ordinal).Count()==count&&assigned.All(name=>name.StartsWith("@Node2D@",StringComparison.Ordinal)),
            "all unnamed children get distinct native-class names, including the first");
        var script=new ExitLifecycleProbe();
        batch.AddChild(script);
        Check(script.Name.StartsWith("@Node@",StringComparison.Ordinal),"script names use the native class");
        var readable=new Node2D();batch.AddChild(readable,forceReadableName:true);
        var readable2=new Node2D();batch.AddChild(readable2,forceReadableName:true);
        Check(readable.Name=="Node2D"&&readable2.Name=="Node2D2","only opt-in produces readable names");
        batch.AddChild(new Node{Name="Cell009"},forceReadableName:true);
        var next=new Node{Name="Cell009"};batch.AddChild(next,forceReadableName:true);
        Check(next.Name=="Cell010","readable numeric tail retains padding");
        var clean=new Node{Name="A/:%@.B"};batch.AddChild(clean);
        Check(clean.Name=="A_____B"&&batch.GetNode(clean.Name)==clean,"user-assigned names sanitize reserved path characters");
        var assignedName=new Node();
        assignedName.Attach("@Packed@1",batch);
        bool duplicatePackedRejected=false;
        try{new Node().Attach("@Packed@1",batch);}catch(InvalidOperationException){duplicatePackedRejected=true;}
        Check(batch.GetNode("@Packed@1")==assignedName&&duplicatePackedRejected,"packed attachment is strict and keeps the serialized name");
        Console.WriteLine($"PASS automatic names, strict packed names, and wide index after tree edits ({count} unnamed adds: {clock.Elapsed.TotalMilliseconds:F1} ms)");
    }

    private sealed class ExitLifecycleProbe : Node
    {
        public int Enters,Exits;
        public Action? AfterEnter,AfterExit,AfterReady;
        public override void _EnterTree(){Enters++;AfterEnter?.Invoke();}
        public override void _ExitTree(){Exits++;AfterExit?.Invoke();}
        public override void _Ready()=>AfterReady?.Invoke();
    }

    private static void SceneExitLifecycle()
    {
        using var tree=new SceneTree(_=>null);
        var parent=new Node();
        var child=new ExitLifecycleProbe();
        parent.AddChild(child);
        tree.Start(parent);
        int exiting=0,exited=0;
        child.TreeExiting+=()=>exiting++;
        child.TreeExited+=()=>exited++;
        child.AfterExit=()=>
        {
            if(child.Exits==1)parent.RemoveChild(child);
        };
        parent.RemoveChild(child);

        var earlyParent=new ExitLifecycleProbe();
        var unentered=new ExitLifecycleProbe();
        var unenteredDescendant=new ExitLifecycleProbe();
        int preEntryExiting=0,preEntryExited=0;
        unentered.TreeExiting+=()=>preEntryExiting++;
        unentered.TreeExited+=()=>
        {
            if(unentered.Parent is null)preEntryExited++;
        };
        unentered.AddChild(unenteredDescendant);
        earlyParent.AddChild(unentered);
        earlyParent.AfterEnter=()=>earlyParent.RemoveChild(unentered);
        tree.Root.AddChild(earlyParent);

        Check(child.Exits==1&&exiting==1&&exited==1&&
            unentered.Exits==0&&unenteredDescendant.Exits==0,
            $"exit notifications must match actual tree membership: reentrant={child.Exits}/{exiting}/{exited}, pre-entry={unentered.Exits}/{unenteredDescendant.Exits}");
        Check(child.Parent is null&&!child.IsInsideTree()&&parent.GetChildCount()==0,
            "reentrant removal leaves the child detached exactly once");
        Check(unentered.Parent is null&&unenteredDescendant.Parent==unentered&&
            unentered.Enters==0&&unenteredDescendant.Enters==0&&earlyParent.GetChildCount()==0&&
            preEntryExiting==0&&preEntryExited==1,
            "pre-entry removal emits only the post-detachment signal, preserving the subtree");

        var destination=new Node();
        tree.Root.AddChild(destination);
        child.AfterExit=()=>
        {
            child.Reparent(destination);
            child.Free();
        };
        parent.AddChild(child);
        parent.RemoveChild(child);
        Check(child.Exits==2&&child.Parent is null&&!child.IsFreed&&destination.GetChildCount()==0,
            "a blocked removal must not reparent or free the exiting child");

        child.AfterExit=null;
        destination.AddChild(child);
        child.Free();
        Check(child.Enters==3&&child.Exits==3&&child.IsFreed&&destination.GetChildCount()==0,
            "guard is released for subsequent add, remove and free");
        unentered.Free();
        Console.WriteLine("PASS single exit notification, no exit before entry, and safe reentrant removal");
    }

    private static void SceneLifecycleCallbackOrder()
    {
        using var tree=new SceneTree(_=>null);
        var root=new Node();
        var outside=new Node{Name="Outside",UniqueNameInOwner=true};
        root.AddChild(outside);outside.Owner=root;
        tree.Start(root);

        List<string> calls=[];
        var parent=new ExitLifecycleProbe();
        var child=new ExitLifecycleProbe
        {
            AfterEnter=()=>calls.Add("child.enter"),
            AfterReady=()=>calls.Add("child.ready")
        };
        parent.AfterEnter=()=>
        {
            calls.Add("parent.enter.begin");
            parent.AddChild(child);
            calls.Add("parent.enter.end");
        };
        parent.AfterReady=()=>calls.Add("parent.ready");
        root.AddChild(parent);
        string actual=string.Join(",",calls);
        parent.Owner=root;
        child.Owner=parent;
        bool exitingWithOldParent=false,exitedWithoutOldParent=false,childOwnerPreserved=false;
        parent.TreeExiting+=()=>exitingWithOldParent=parent.GetParent()==root&&parent.IsInsideTree()&&
            parent.GetNodeOrNull<Node>("%Outside")==outside;
        parent.TreeExited+=()=>exitedWithoutOldParent=parent.GetParent() is null&&!parent.IsInsideTree()&&
            parent.Owner is null&&parent.GetNodeOrNull<Node>("%Outside") is null;
        child.TreeExited+=()=>childOwnerPreserved=child.GetParent()==parent&&child.Owner==parent&&!child.IsInsideTree();
        root.RemoveChild(parent);
        Check(actual=="parent.enter.begin,child.enter,parent.enter.end,child.ready,parent.ready"&&
            exitingWithOldParent&&exitedWithoutOldParent&&childOwnerPreserved,
            $"lifecycle order: {actual}; exiting attached={exitingWithOldParent}, exited detached={exitedWithoutOldParent}, internal owner={childOwnerPreserved}");
        parent.Free();

        var from=new Node();
        var to=new Node();
        var moved=new Node();
        var nested=new Node();
        root.AddChild(from);root.AddChild(to);
        from.AddChild(moved);moved.AddChild(nested);
        moved.Owner=root;nested.Owner=root;
        moved.Reparent(to);
        Check(moved.Parent==to&&moved.Owner==root&&nested.Owner==root,
            "reparent restores an owner that is still a common ancestor");
        Console.WriteLine("PASS child ready after parent enter, detached tree_exited and owner scopes");
    }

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

    private sealed class ScheduledProbe : Node
    {
        internal int Idle,Fixed;
        internal Action? DuringIdle,DuringFixed;
        public override void _Process(double delta){Idle++;DuringIdle?.Invoke();}
        public override void _PhysicsProcess(double delta){Fixed++;DuringFixed?.Invoke();}
    }
    private sealed class ScheduledTimer : Godot.Timer
    {
        internal int Idle;
        public override void _Process(double delta)=>Idle++;
    }
    private static void AncestorScopes(ActionState state)
    {
        using var tree=new SceneTree(_=>null){ViewportSize=new(640,360)};
        var scene=new Node();
        var outer=new Window{ForceNative=true,Visible=false};
        var inner=new Window{Visible=true};
        var group=new Node();
        var child=new ScheduledProbe();
        var content=new Control();
        group.AddChild(child);group.AddChild(content);inner.AddChild(group);outer.AddChild(inner);
        scene.AddChild(outer);

        tree.Start(scene);
        var loop=new FrameLoop(60);
        void Tick()=>loop.Tick(tree.Root,state,1d/60);
        Check(child.GetWindow()==inner&&child.NativeWindowOwner()==outer,"embedded window and native surface resolve independently");
        Check(child.CanProcess()&&!content.IsVisibleInTree(),"hidden outer native window gates drawing but not processing");
        var tween=child.CreateTween();
        int completed=0;
        tween.TweenCallback(Callable.From(()=>completed++));
        Tick();
        Check(child.Idle==1&&child.Fixed==1&&completed==1,
            "idle, physics and a node-bound tween all advance beneath a hidden window");

        outer.Show();Tick();
        Check(child.Idle==2&&child.Fixed==2&&content.IsVisibleInTree(),"show restores drawing without interrupting frame callbacks");
        inner.Hide();Tick();
        Check(child.Idle==3&&child.Fixed==3&&!content.IsVisibleInTree(),"inner hide takes effect without pausing or reattaching");
        group.Reparent(scene);Tick();
        Check(child.Idle==4&&child.Fixed==4&&content.IsVisibleInTree()&&child.GetWindow()==tree.Root&&child.NativeWindowOwner() is null,
            "reparent out of window clears visibility and window-owner scopes");
        group.Reparent(inner);Tick();
        Check(child.Idle==5&&child.Fixed==5&&!content.IsVisibleInTree(),"reparent into hidden window inherits visibility immediately");
        inner.Show();
        var panel=new PopupPanel();
        scene.AddChild(panel);
        group.Reparent(panel);Tick();
        Check(child.Idle==6&&child.Fixed==6&&!content.IsVisibleInTree(),"unshown popup hides descendants without pausing them");
        panel.Popup(new(new(20,20),new(200,100)));Tick();
        Check(child.Idle==7&&child.Fixed==7&&content.IsVisibleInTree(),"popup show restores drawing");
        panel.Hide();
        panel.RemoveChild(group);
        Check(group.IsDialogBranchVisible()&&child.NativeWindowOwner() is null&&!child.CanProcess(),
            "detached branch does not retain former window ancestors");

        var gate=new Node();
        var deeper=new Node();
        var separate=new Node{ProcessMode=Node.ProcessModeEnum.Always};
        var independent=new ScheduledProbe();
        separate.AddChild(independent);deeper.AddChild(separate);gate.AddChild(deeper);
        deeper.AddChild(group);scene.AddChild(gate);
        var blocker=new ScheduledProbe{ProcessPriority=-1};
        scene.AddChild(blocker);
        bool enabled=true;
        blocker.DuringIdle=()=>{if(enabled)gate.ProcessMode=Node.ProcessModeEnum.Disabled;};
        int before=child.Idle;
        Tick();
        Check(child.Idle==before&&!child.CanProcess()&&independent.Idle==1,
            "mode changes during dispatch affect later descendants, but stop at explicit child modes");
        enabled=false;
        gate.ProcessMode=Node.ProcessModeEnum.WhenPaused;
        Check(!child.CanProcess(),"explicit-to-explicit change is reflected by the cached owner");
        tree.Paused=true;Tick();
        Check(child.Idle==before+1&&independent.Idle==2,"tree pause state is evaluated live");
        gate.ProcessMode=Node.ProcessModeEnum.Inherit;
        Check(!child.CanProcess()&&independent.CanProcess(),"clearing a mode resumes inheritance, not the cached old mode");
        tree.Root.ProcessMode=Node.ProcessModeEnum.Always;
        Check(child.CanProcess(),"changing the root refreshes inherited mode");
        tree.Paused=false;
        inner.ProcessMode=Node.ProcessModeEnum.Disabled;
        group.Reparent(inner);
        Check(!child.CanProcess(),"reparent inherits destination process owner");
        inner.ProcessMode=Node.ProcessModeEnum.Inherit;
        Check(child.CanProcess()&&child.NativeWindowOwner()==outer,"clearing destination mode finds the new inherited owner");

        var empty=new Window{Visible=false};
        scene.AddChild(empty);
        Check(empty.NativeWindowOwner() is null&&empty.CanProcess()&&!empty.IsDialogBranchVisible(),"hidden embedded scope baseline");
        empty.ForceNative=true;
        Check(empty.NativeWindowOwner()==empty&&empty.CanProcess()&&!empty.IsDialogBranchVisible(),"restyled native window uses its new surface immediately");
        empty.ForceNative=false;
        Check(empty.NativeWindowOwner() is null&&empty.CanProcess()&&!empty.IsDialogBranchVisible(),"switching surface back leaves no stale native owner");
        Console.WriteLine("PASS window ancestry, visibility, and live inherited frame modes");
    }

    private static void FrameUpdateLists(ActionState state)
    {
        using(var tree=new SceneTree(_=>null))
        {
            var root=new Node();
            var mover=new ScheduledProbe();
            var dormant=new ScheduledTimer();
            var removed=new ScheduledProbe();
            var toggled=new ScheduledProbe();
            dormant.SetProcess(false);mover.SetPhysicsProcess(false);
            removed.SetPhysicsProcess(false);toggled.SetPhysicsProcess(false);
            var branch=new Node();
            root.AddChild(mover);root.AddChild(dormant);branch.AddChild(removed);
            root.AddChild(branch);root.AddChild(toggled);
            tree.Start(root);
            dormant.Start(2);
            mover.DuringIdle=()=>
            {
                // An internal timer's idle membership must not admit a newly enabled
                // user callback into an already-running phase.
                dormant.SetProcess(true);
                toggled.SetProcess(false);toggled.SetProcess(true);
                branch.RemoveChild(removed);branch.AddChild(removed);
                mover.DuringIdle=null;
            };
            var loop=new FrameLoop(60);
            loop.Tick(tree.Root,state,.1);
            Check(dormant.Idle==0&&dormant.TimeLeft<2&&removed.Idle==0&&toggled.Idle==0,
                "internal-only entry, re-add and disable/re-enable do not revive a stale idle slot");
            loop.Tick(tree.Root,state,0);
            Check(dormant.Idle==1&&removed.Idle==1&&toggled.Idle==1,
                "new or re-enabled callbacks run once at the next idle boundary");

            toggled.SetProcess(false);
            void EnableBeforeList()=>toggled.SetProcess(true);
            tree.ProcessFrame+=EnableBeforeList;
            loop.Tick(tree.Root,state,0);
            tree.ProcessFrame-=EnableBeforeList;
            Check(toggled.Idle==2,"process frame signal runs before the phase takes its list");

            mover.DuringIdle=()=>removed.SetProcess(false);
            loop.Tick(tree.Root,state,0);
            Check(removed.Idle==2,"disabling a later node skips it immediately");
        }
        using(var tree=new SceneTree(_=>null))
        {
            var first=new ScheduledProbe();
            var second=new ScheduledProbe();
            var third=new ScheduledProbe();
            second.SetPhysicsProcess(false);
            third.SetProcess(false);
            var root=new Node();
            root.AddChild(first);root.AddChild(second);root.AddChild(third);
            tree.Start(root);
            first.DuringFixed=()=>{second.SetPhysicsProcess(true);third.SetProcess(true);};
            var loop=new FrameLoop(60);
            loop.Tick(tree.Root,state,1.0/60);
            Check(second.Fixed==0&&third.Idle==1,"fixed phase defers its own additions but can enroll the later idle phase");
            loop.Tick(tree.Root,state,1.0/60);
            Check(second.Fixed==1&&third.Idle==2,"fixed and idle lists advance independently");

            var group=new Node{ProcessMode=Node.ProcessModeEnum.WhenPaused};
            var child=new ScheduledProbe();
            group.AddChild(child);root.AddChild(group);
            loop.Tick(tree.Root,state,0);
            Check(child.Idle==0,"registered node inherits a paused-only mode while the tree is running");
            tree.Paused=true;
            loop.Tick(tree.Root,state,0);
            Check(child.Idle==1,"paused-only mode takes effect without rebuilding membership");
            group.ProcessMode=Node.ProcessModeEnum.Disabled;
            loop.Tick(tree.Root,state,0);
            Check(child.Idle==1,"mode changes never leave behind a callback in the current list");
        }
        using(var tree=new SceneTree(_=>null))
        {
            List<string> report=[];
            var root=new Node();
            var a=new Node{Name="A"};
            var b=new Node{Name="B"};
            var a1=new ProcessOrderProbe("a1",report);
            var a2=new ProcessOrderProbe("a2",report);
            var b1=new ProcessOrderProbe("b1",report);
            a.AddChild(a1);a.AddChild(a2);b.AddChild(b1);root.AddChild(a);root.AddChild(b);
            tree.Start(root);
            var loop=new FrameLoop(60);
            loop.Tick(tree.Root,state,0);
            Check(report.SequenceEqual(new[]{"a1","a2","b1"}),"active order follows scene preorder");
            report.Clear();root.MoveChild(b,0);a.MoveChild(a2,0);
            loop.Tick(tree.Root,state,0);
            Check(report.SequenceEqual(new[]{"b1","a2","a1"}),"moving inactive parent reorders active descendants");
        }
        Console.WriteLine("PASS active frame lists, phase boundaries, removal, pause and tree order");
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
