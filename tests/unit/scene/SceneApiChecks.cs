using Godot;

internal static partial class UnitChecks
{
    private sealed class GroupProbe:Node2D
    {
        public Action? OnNotice;
        public int ReadyCalls;
        public override void _Ready()=>ReadyCalls++;
        public override void _Notification(int what){if(what==42)OnNotice?.Invoke();}
    }

    private static void SceneQueryAndGroupApis()
    {
        using var tree=new SceneTree(_=>null);
        var scene=new Node{Name="Stage"};
        var folder=new Node{Name="Actors"};
        var left=new GroupProbe{Name="UnitA",UniqueNameInOwner=true};
        var right=new GroupProbe{Name="UnitB"};
        var hidden=new Node{Name="Scratch"};
        var deeper=new GroupProbe{Name="UnitHidden"};
        var dot=new GroupProbe{Name="Unit."};
        scene.AddChild(folder);folder.Owner=scene;
        scene.AddChild(hidden);
        folder.AddChild(left);left.Owner=scene;
        folder.AddChild(right);right.Owner=scene;
        folder.AddChild(dot,@internal:Node.InternalMode.Back);dot.Owner=scene;
        hidden.AddChild(deeper);deeper.Owner=scene;
        left.AddToGroup("units",persistent:true);left.AddToGroup("units");
        right.AddToGroup("units");
        bool inReady=false;
        left.Ready+=()=>inReady=tree.HasGroup("units")&&tree.GetFirstNodeInGroup("units")==left;
        tree.Start(scene);
        Check(inReady&&tree.GetNodeCountInGroup("units")==2&&left.GetGroups().Count==1&&left.PersistentGroups.Single().Value=="units",
            "authored group is available in Ready; duplicate registrations preserve persistence");
        Check(tree.GetFirstNodeInGroup("units")==left&&tree.GetNodesInGroup("units").SequenceEqual([left,right]),"group tree order");
        folder.MoveChild(right,0);
        Check(tree.GetFirstNodeInGroup("units")==right&&tree.GetNodesInGroup("units").SequenceEqual([right,left]),"group follows reordering");
        Check(left.GetPath().ToString()=="/root/Stage/Actors/UnitA"&&right.GetNode(left.GetPath())==left&&
            !right.HasNode("/Stage/Actors/UnitA")&&right.GetNodeOrNull("/root")==tree.Root,"absolute paths use the actual root");
        Check(right.GetPathTo(left).ToString()=="../UnitA"&&right.GetPathTo(left,true).ToString()=="%UnitA"&&
            right.GetNode(right.GetPathTo(left,true))==left&&folder.GetPathTo(folder).ToString()==".","relative and unique node paths");
        var detached=new Node{Name="Detached"};
        Check(detached.GetPath().IsEmpty&&detached.GetPathTo(left).IsEmpty&&detached.GetNodeOrNull(left.GetPath()) is null,
            "disconnected nodes have no resolvable absolute or relative path");
        Check(scene.FindChild("Unit?")==right&&scene.FindChild("Unit*",recursive:false) is null&&
            scene.FindChildren("Unit*",nameof(Node2D)).SequenceEqual([right,left,dot]),"search in tree order including owned internal nodes");
        Check(dot.Name=="Unit_"&&scene.FindChildren("Unit?","",owned:false).SequenceEqual([right,left,dot])&&
            scene.FindChild("UnitHidden",owned:false)==deeper&&left.FindParent("Act*")==folder&&folder.GetChild(-1,true)==dot,
            "wildcards, owner filtering and internal child access");

        var order=new List<string>();
        right.OnNotice=()=>order.Add("right");
        left.OnNotice=()=>order.Add("left");
        tree.NotifyGroupFlags(SceneTree.GroupCallFlags.Reverse|SceneTree.GroupCallFlags.Deferred,"units",42);
        Check(order.Count==0,"deferred group notification is not synchronous");
        tree.Flush();
        Check(order.SequenceEqual(["left","right"]),"reverse deferred notification");
        order.Clear();
        right.OnNotice=()=>{order.Add("right");folder.RemoveChild(left);};
        tree.NotifyGroup("units",42);
        Check(order.SequenceEqual(["right"])&&left.IsInGroup("units")&&tree.GetNodeCountInGroup("units")==1,
            "detached member is skipped during notification but retains its local groups");
        left.RequestReady();
        Check(!left.IsNodeReady(),"request ready marks the node as not ready");
        folder.AddChild(left);
        Check(left.ReadyCalls==2&&left.IsNodeReady()&&tree.GetNodeCountInGroup("units")==2,"request ready and group registration on reattachment");
        folder.RemoveChild(left);folder.AddChild(left);
        Check(left.ReadyCalls==2,"subsequent reattachment does not repeat Ready");
        left.Free();right.RemoveFromGroup("units");
        Check(!tree.HasGroup("units")&&tree.GetNodesInGroup("units").Count==0,"freeing and leaving remove tree membership");
        Console.WriteLine("PASS node queries and groups across ordering, notifications and reattachment");
    }

    private static void ListAndOptionQueries()
    {
        var list=new ItemList{Size=new(140,160),TooltipText="list"};
        list.AddItem("first");list.AddItem("second");
        var first=list.GetItemRect(0).GetCenter();var second=list.GetItemRect(1).GetCenter();
        Check(list.GetTooltip(first)=="first"&&list.IsItemTooltipEnabled(0),"row text is the default tooltip");
        list.SetItemTooltip(-1,"custom");
        Check(list.GetTooltip(second)=="custom"&&list.GetTooltip(new(139,155))=="list","custom tooltip and outside fallback");
        list.SetItemTooltipEnabled(-1,false);
        Check(list.GetTooltip(second)==""&&!list.IsItemTooltipEnabled(1),"disabled row suppresses its tooltip");

        var option=new OptionButton();
        option.AddSeparator("Group picker");
        option.AddItem("unavailable",20);option.SetItemDisabled(1,true);
        option.AddItem("ready",30);option.SetItemMetadata(2,"payload");
        option.AddItem("last",40);
        Check(option.IsItemSeparator(0)&&option.HasSelectableItems()&&option.GetSelectableItem()==2&&
            option.GetSelectableItem(true)==3,"separator and disabled rows are skipped in both directions");
        Check(option.GetSelectedMetadata().VariantType==Variant.Type.Nil,"empty selection has no metadata");
        option.Select(2);
        Check(option.GetSelectedMetadata().AsString()=="payload"&&option.GetSelectedId()==30,"selection exposes stored metadata");
        option.SetItemDisabled(2,true);option.SetItemDisabled(3,true);
        Check(!option.HasSelectableItems()&&option.GetSelectableItem()==-1,"no selectable rows");
        Console.WriteLine("PASS list row tooltips and option selection queries");
    }
}
