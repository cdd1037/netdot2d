using Godot;
public partial class UiVerify:Node
{
    public override async void _Ready()
    {
        try
        {
            var view=new SubViewport{Size=new Vector2I(320,200)};
            AddChild(view);
            var demo=GD.Load<PackedScene>("res://scenes/UiMain.tscn").Instantiate();
            view.AddChild(demo);
            var probe=demo.GetNode<Demo.UiProbe>("Hud/Panel");
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            probe.Report("small");
            view.Size=new(448,264);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            probe.Report("large");
            probe.BeginFocus();
            InputKey(view,Key.Tab);InputKey(view,Key.Tab);InputKey(view,Key.Enter);
            InputKey(view,Key.Tab,true);InputKey(view,Key.Enter);
            view.QueueFree();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            GetTree().Quit();
        }
        catch(Exception e){GD.PushError(e.ToString());GetTree().Quit(1);}
    }
    private static void InputKey(SubViewport view,Key key,bool shift=false)
    {
        view.PushInput(new InputEventKey{Keycode=key,Pressed=true,ShiftPressed=shift});
        view.PushInput(new InputEventKey{Keycode=key,Pressed=false,ShiftPressed=shift});
    }
}
