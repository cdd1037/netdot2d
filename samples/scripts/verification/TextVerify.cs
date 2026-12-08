using Godot;
public partial class TextVerify:Node
{
    public override async void _Ready()
    {
        try
        {
            var args=OS.GetCmdlineUserArgs();
            if(args.Length!=1)throw new ArgumentException("pass a PNG filename");
            var view=new SubViewport{Size=new Vector2I(320,200),RenderTargetUpdateMode=SubViewport.UpdateMode.Always};
            AddChild(view);
            var demo=GD.Load<PackedScene>("res://scenes/TextMain.tscn").Instantiate();
            view.AddChild(demo);
            var probe=demo.GetNode<Demo.TextProbe>("TextLayer/Example");
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            probe.Report("small");
            var p=new Vector2(270,55);
            view.PushInput(new InputEventMouseMotion{Position=p,GlobalPosition=p},true);
            view.PushInput(new InputEventMouseButton{Position=p,GlobalPosition=p,Pressed=true,ButtonIndex=MouseButton.Left},true);
            view.PushInput(new InputEventMouseButton{Position=p,GlobalPosition=p,Pressed=false,ButtonIndex=MouseButton.Left},true);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            probe.Report("changed");
            view.Size=new(448,264);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            probe.Report("large");
            if(DisplayServer.GetName()!="headless")
            {
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                if(view.GetTexture().GetImage().SavePng(args[0])!=Error.Ok)throw new IOException("snapshot write failed");
            }
            view.QueueFree();
            await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            GetTree().Quit();
        }
        catch(Exception e){GD.PushError(e.ToString());GetTree().Quit(1);}
    }
}
