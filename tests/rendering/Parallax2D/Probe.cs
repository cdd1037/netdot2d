using System;
using Godot;

public partial class Probe : Node2D
{
    public override void _Ready()
    {
        var camera=GetNode<Camera2D>("Camera");
        var layer=GetNode<Parallax2D>("Far");
        if(layer.ScrollScale!=new Vector2(.5f,-.25f)||layer.ScrollOffset!=new Vector2(3,2)||
           layer.RepeatSize!=new Vector2(16,12)||layer.RepeatTimes!=11)
            throw new Exception("Parallax2D scene properties did not round-trip.");
        var mode=Environment.GetEnvironmentVariable("PARALLAX_TEST");
        switch(mode)
        {
            case "east": camera.Position=new(50,20);break;
            case "west": camera.Position=new(-246,-232);break;
            case "long":
                camera.LimitLeft=int.MinValue;camera.LimitRight=int.MaxValue;
                camera.LimitTop=int.MinValue;camera.LimitBottom=int.MaxValue;
                camera.Position=new(67_108_864,-67_108_864);
                break;
            case "manual":
                camera.Position=new(-24,20);
                layer.ScrollScale=new(0,0);
                layer.RepeatSize=new(16,0);
                layer.ScrollOffset=new(-5,14);
                break;
            case "finite":
                layer.RepeatTimes=1;
                layer.RepeatSize=new(0,12);
                layer.ScrollOffset=new(3,0);
                break;
            case "zoom":
                camera.Position=new(4,8);
                camera.Zoom=new(2,2);
                break;
        }
        // Exercise both cached _Draw instructions and the optimized sprite path.
        var tile=layer.GetNode<Node2D>("FarTile");
        if(mode=="manual")
            tile.Draw+=()=>
            {
                tile.DrawRect(new Rect2(0,0,16,12),Colors.Red);
                tile.DrawRect(new Rect2(0,0,5,4),Colors.Blue);
            };
        else
        {
            using var img=Image.CreateEmpty(16,12,false,Image.Format.Rgba8);
            for(int y=0;y<12;y++)
                for(int x=0;x<16;x++)img.SetPixel(x,y,x<5&&y<4?Colors.Blue:Colors.Red);
            tile.AddChild(new Sprite2D {Centered=false,Texture=ImageTexture.CreateFromImage(img)});
        }
    }
}
