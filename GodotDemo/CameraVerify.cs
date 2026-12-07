using Godot;

public partial class CameraVerify : Node
{
    public override async void _Ready()
    {
        try
        {
            string output=OS.GetCmdlineUserArgs().Single();
            var view=new SubViewport{Size=new Vector2I(320,200),RenderTargetUpdateMode=SubViewport.UpdateMode.Always,CanvasItemDefaultTextureFilter=Viewport.DefaultCanvasItemTextureFilter.Nearest};
            AddChild(view);
            view.AddChild(GD.Load<PackedScene>("res://CameraMain.tscn").Instantiate());
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            if(view.GetTexture().GetImage().SavePng(output)!=Error.Ok)throw new IOException("snapshot write failed");
            GetTree().Quit();
        }
        catch(Exception e){GD.PushError(e.ToString());GetTree().Quit(1);}
    }
}
