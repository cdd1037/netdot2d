using Godot;

namespace Demo;

public partial class CameraProbe : Node2D
{
    public override void _Ready()
    {
        var parent=GetNode<Node2D>("Follow");
        var camera=GetNode<Camera2D>("Follow/Camera");
        var alt=GetNode<Camera2D>("Alt");
        var sprite=GetNode<Sprite2D>("Follow/World");
        var hud=GetNode<Sprite2D>("Hud/Marker");
        var gap=GetNode<Node2D>("Follow/Gap/Node");
        var local=new Vector2(2,5);
        GD.Print($"CAM initial current={camera.IsCurrent()} alt={alt.IsCurrent()}");
        Coord("initial center",camera.GetScreenCenterPosition());
        Coord("initial target",camera.GetTargetPosition());
        Coord("child local to world",sprite.ToGlobal(local));
        Coord("child inverse",sprite.ToLocal(sprite.ToGlobal(local)));
        Coord("plain node breaks inheritance",gap.GlobalPosition);
        sprite.GlobalPosition=new Vector2(115,90);
        Coord("global setter local",sprite.Position);
        parent.Position+=new Vector2(8,4);
        camera.ForceUpdateScroll();
        Coord("following center",camera.GetScreenCenterPosition());
        alt.MakeCurrent();
        alt.ForceUpdateScroll();
        GD.Print($"CAM alternate current={alt.IsCurrent()}");
        Coord("alternate screen",sprite.GetGlobalTransformWithCanvas().Origin);
        alt.Enabled=false;
        camera.ForceUpdateScroll();
        GD.Print($"CAM restored current={camera.IsCurrent()}");
        Coord("final world screen",sprite.GetGlobalTransformWithCanvas().Origin);
        Coord("final hud screen",hud.GetGlobalTransformWithCanvas().Origin);

        var followPosition=parent.Position;
        parent.Position+=new Vector2(200,-200);
        camera.ForceUpdateScroll();
        Coord("hard limits after offset",camera.GetScreenCenterPosition());
        camera.SetLimit(Side.Right,100);
        camera.ForceUpdateScroll();
        Coord("viewport wider than limits",camera.GetScreenCenterPosition());
        camera.LimitEnabled=false;
        camera.ForceUpdateScroll();
        Coord("limits disabled",camera.GetScreenCenterPosition());
        parent.Position=followPosition;
        camera.LimitRight=220;
        camera.LimitEnabled=true;
        camera.ForceUpdateScroll();
    }
    private static void Coord(string label,Vector2 v)=>
        GD.Print(FormattableString.Invariant($"CAM {label} {Clean(v.X):0.###},{Clean(v.Y):0.###}"));
    private static float Clean(float v)=>MathF.Abs(v)<0.0001f?0:v;
}
