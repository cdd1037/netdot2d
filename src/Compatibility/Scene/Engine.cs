namespace Godot;

public static class Engine
{
    private static double _timeScale=1;
    public static double TimeScale
    {
        get=>Volatile.Read(ref _timeScale);
        set
        {
            if(!double.IsFinite(value)||value<0)throw new ArgumentOutOfRangeException(nameof(value));
            Volatile.Write(ref _timeScale,value);
        }
    }
    public static SceneTree? GetMainLoop()=>SceneTree.Active;
    public static bool IsInPhysicsFrame()=>Input.State.InPhysics;
    public static long GetPhysicsFrames()=>Input.State.PhysicsFrames;
    public static long GetProcessFrames()=>Input.State.ProcessFrames;
    public static bool IsEmbeddedInEditor()=>false;
    internal static double ProcessDelta {get;set;}
}
