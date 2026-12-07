using Godot;

public partial class CameraVerify : Node
{
    public override async void _Ready()
    {
        try
        {
            var args=OS.GetCmdlineUserArgs();
            string output=args[0];
            string scene=args.Length>1?args[1]:"res://CameraMain.tscn";
            var view=new SubViewport{Size=new Vector2I(320,200),RenderTargetUpdateMode=SubViewport.UpdateMode.Always,CanvasItemDefaultTextureFilter=Viewport.DefaultCanvasItemTextureFilter.Nearest};
            AddChild(view);
            view.AddChild(GD.Load<PackedScene>(scene).Instantiate());
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
            if(view.GetTexture().GetImage().SavePng(output)!=Error.Ok)throw new IOException("snapshot write failed");
            GetTree().Quit();
        }
        catch(Exception e){GD.PushError(e.ToString());GetTree().Quit(1);}
    }
}
