using Godot;

public partial class CanvasFontVerify : Node
{
    public override async void _Ready()
    {
        try
        {
            string output=OS.GetCmdlineUserArgs().Single();
            var view=new SubViewport
            {
                Size=new(320,200),Size2DOverride=new(320,200),Size2DOverrideStretch=true,
                RenderTargetUpdateMode=SubViewport.UpdateMode.Always
            };
            AddChild(view);
            var root=GD.Load<PackedScene>("res://scenes/CanvasFontMain.tscn").Instantiate();
            view.AddChild(root);
            var label=root.GetNode<Label>("Hud/Caption");
            foreach(int scale in new[]{1,2,1})
            {
                view.Size=new(320*scale,200*scale);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);
                GD.Print($"DENSITY scale={view.GetOversampling():0.##} layout={label.Size.X},{label.Size.Y} lines={label.GetLineCount()}");
                if(view.GetTexture().GetImage().SavePng($"{output}-{scale}.png")!=Error.Ok)throw new IOException("snapshot write failed");
            }
            GetTree().Quit();
        }
        catch(Exception e){GD.PushError(e.ToString());GetTree().Quit(1);}
    }
}
