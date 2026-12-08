using Godot;
public partial class AudioVerify : Node
{
    public override async void _Ready()
    {
        var demo=GD.Load<PackedScene>("res://scenes/AudioMain.tscn").Instantiate();
        AddChild(demo);
        await ToSignal(GetTree().CreateTimer(.5),SceneTreeTimer.SignalName.Timeout);
        var music=demo.GetNode<AudioStreamPlayer>("Audio/Music");
        GD.Print(music.Playing?"AUDIO_TRACE music still looping":"AUDIO_TRACE unexpected music stopped");
        bool passed=music.Playing;
        music.Stop();
        demo.QueueFree();
        await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
        GetTree().Quit(passed?0:1);
    }
}
