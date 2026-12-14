using Godot;

internal static partial class UnitChecks
{
    private static void CameraStretchAndDrag()
    {
        using var tree=new SceneTree(_=>null){ViewportSize=new(200,100)};
        var world=new Node2D();
        var camera=new Camera2D {LimitEnabled=false,DragHorizontalEnabled=true,DragLeftMargin=.25f,DragRightMargin=.25f};
        world.AddChild(camera);tree.Start(world);
        Near(camera.GetScreenCenterPosition(),Vector2.Zero,"initial camera center");
        camera.Position=new(20,5);
        Near(camera.GetScreenCenterPosition(),new(0,5),"horizontal drag retains center inside margin while other axis follows");
        camera.Position=new(70,6);
        Near(camera.GetScreenCenterPosition(),new(45,6),"camera scrolls only after passing drag margin");
        camera.DragHorizontalOffset=-.5f;
        Near(camera.GetScreenCenterPosition(),new(57.5f,6),"script offset repositions the drag center");
        camera.DragHorizontalOffset=0;
        camera.DragHorizontalEnabled=false;
        camera.IgnoreRotation=false;
        camera.Zoom=new(2,4);
        camera.RotationDegrees=90;
        var inverse=tree.Root.CanvasTransform.AffineInverse();
        Near(inverse.X,new(0,.5f),"rotation retains independently scaled x basis");
        Near(inverse.Y,new(-.25f,0),"rotation retains independently scaled y basis");
        Near(camera.GetScreenCenterPosition(),camera.Position,"rotated nonuniform zoom centers the viewport");
        camera.RotationDegrees=170;
        camera.RotationSmoothingEnabled=true;
        camera.RotationDegrees=-170;
        camera.Advance(.1,false);
        Near(new(camera.GetScreenRotation(),0),new(MathF.PI,0),"rotation smoothing crosses ±pi by the shortest path");
        var before=tree.Root.CanvasTransform;
        Check(tree.Root.CanvasTransform==before,"reading the camera transform does not advance rotation smoothing");
        camera.PositionSmoothingEnabled=true;
        camera.PositionSmoothingSpeed=-5;
        camera.RotationSmoothingSpeed=-5;
        before=tree.Root.CanvasTransform;
        camera.Position+=new Vector2(30,20);
        camera.RotationDegrees=45;
        camera.Advance(.1,false);
        Check(camera.PositionSmoothingSpeed==0&&camera.RotationSmoothingSpeed==0&&tree.Root.CanvasTransform==before,
            "negative smoothing speeds clamp to zero rather than moving the camera away from its target");
        Console.WriteLine("PASS camera drag margins, nonuniform zoom and shortest-arc rotation smoothing");
    }
}
