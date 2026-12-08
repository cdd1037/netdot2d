using Godot;
namespace Demo;
public partial class SceneTitle : Node2D
{
    private Node _first=null!;
    public override void _Ready()
    {
        GD.Print("SCENE title ready");
        var pack=GD.Load<PackedScene>("res://scenes/ScenePickup.tscn")!;
        _first=pack.Instantiate<Node2D>();
        _first.Name="First";
        var second=pack.Instantiate<Node2D>();
        second.Name="Second";
        AddChild(_first);AddChild(second);
        _first.QueueFree();
        GD.Print($"SCENE queued={_first.IsQueuedForDeletion()} children={GetChildCount()} instances={_first!=second}");
    }
    public override void _Process(double delta)
    {
        if(GetChildCount()!=1)return;
        SetProcess(false);
        GD.Print("SCENE queue flushed");
        Callable.From(Go).CallDeferred();
    }
    private void Go()
    {
        var tree=GetTree()!;
        tree.SceneChanged+=()=>GD.Print($"SCENE changed {tree.CurrentScene!.Name}");
        GD.Print("SCENE deferred");
        if (tree.ChangeSceneToFile("res://scenes/SceneUnused.tscn")!=Error.Ok) throw new InvalidOperationException();
        GD.Print($"SCENE detached={tree.CurrentScene is null&&!IsInsideTree()}");
        if (tree.ChangeSceneToFile("res://scenes/SceneLevel.tscn")!=Error.Ok) throw new InvalidOperationException();
    }
    public override void _ExitTree()=>GD.Print("SCENE title exit");
}
