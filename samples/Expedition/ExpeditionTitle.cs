using Godot;

namespace Demo.Expedition;

public partial class ExpeditionTitle:Node
{
    public override void _Ready()
    {
        var resume=GetNode<Button>("UI/Continue");
        resume.Disabled=!ExpeditionSave.TryRead(out _);
        GD.Print($"TRAIL title continue={!resume.Disabled}");
        GetNode<Button>("UI/New").Pressed+=()=>Open(false);
        resume.Pressed+=()=>Open(true);
        GetNode<Button>("UI/Quit").Pressed+=()=>GetTree()!.Quit();
    }
    private void Open(bool resume)
    {
        ExpeditionSave.ResumeRequested=resume;
        if(GetTree()!.ChangeSceneToFile("res://Expedition/World.tscn")!=Error.Ok)
            throw new InvalidOperationException("World scene missing from export");
    }
}
