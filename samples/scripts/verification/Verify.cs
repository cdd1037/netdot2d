using Godot;
public partial class Verify : Node
{
    public override async void _Ready()
    {
        try
        {
            var args=OS.GetCmdlineUserArgs();
            if(args.Length is <1 or >2)throw new ArgumentException("Pass an output PNG path");
            var root=GD.Load<PackedScene>(args.Length==2?args[1]:"res://scenes/Main.tscn").Instantiate();
            AddChild(root);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            Event(true,40,140);Event(false,190,145); // release outside: must not emit.
            Event(true,40,140);Event(false,40,140);
            Event(true,40,140);Event(false,40,140);
            if(DisplayServer.GetName()!="headless")
            {
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                if(GetViewport().GetTexture().GetImage().SavePng(args[0])!=Error.Ok)
                    throw new IOException("Snapshot could not be written.");
            }
            GetTree().Quit();
        }
        catch(Exception e){GD.PushError(e.ToString());GetTree().Quit(1);}
    }
    private static void Event(bool pressed,float x,float y)
    {
        var v=new Vector2(x,y);
        Input.ParseInputEvent(new InputEventMouseMotion{Position=v,GlobalPosition=v});
        Input.ParseInputEvent(new InputEventMouseButton{Position=v,GlobalPosition=v,ButtonIndex=MouseButton.Left,Pressed=pressed});
        Input.FlushBufferedEvents();
    }
}
