using Godot;

internal static partial class UnitChecks
{
    private sealed class AudioLifecycleNode : AudioStreamPlayer
    {
        public int Exits;
        public override void _ExitTree()=>Exits++; // Script does not call base.
        public override void _EnterTree() { }
    }

    private sealed class LifecycleMixer : IAudioHost
    {
        public int Starts,Stops;
        public void Play(AudioStreamPlayer node,AudioStream stream,float position,int generation)=>Starts++;
        public void Stop(AudioStreamPlayer node)=>Stops++;
        public void PlayGenerator(AudioStreamPlayer node,AudioStreamGeneratorPlayback playback,int generation)=>Starts++;
    }

    private static void AudioNodeLifetime()
    {
        {
            var volume=new AudioStreamPlayer();
            volume.VolumeLinear=.5f;
            Check(MathF.Abs(volume.VolumeDb-20*MathF.Log10(.5f))<.0001f&&MathF.Abs(volume.Gain-.5f)<.0001f,
                "linear volume drives the mixer and keeps decibels synchronized");
            volume.VolumeLinear=0;
            Check(float.IsNegativeInfinity(volume.VolumeDb)&&volume.Gain==0,"linear zero mutes the audio player");
            volume.VolumeDb=0;
            Check(volume.VolumeLinear==1,"decibel volume updates the linear accessor");
        }
        using var tree=new SceneTree(_=>null);
        var root=new Node();
        tree.Start(root);
        var mixer=new LifecycleMixer();
        using var shared=new AudioStreamWav("sample",48000,1,0,0);
        var player=new AudioLifecycleNode{Host=mixer,Stream=shared};
        root.AddChild(player);
        player.Play();
        root.RemoveChild(player);
        Check(player.Exits==1&&player.StreamPaused&&player.Playing&&mixer.Starts==1&&mixer.Stops==0,
            "detaching from the tree pauses without removing an existing voice");
        root.AddChild(player);
        Check(!player.StreamPaused&&player.Playing&&mixer.Starts==1,"reattaching resumes the same voice");
        player.StreamPaused=true;
        root.RemoveChild(player);
        root.AddChild(player);
        Check(player.StreamPaused,"reattachment does not clear an explicit pause");
        player.StreamPaused=false;
        root.RemoveChild(player);
        player.Free();
        Check(mixer.Stops==1&&!player.Playing&&player.Stream is null&&!shared.Disposed,
            "freeing a detached player stops the voice and releases, but does not dispose, its shared stream");

        var positional=new AudioStreamPlayer2D{Stream=shared};
        var child=(AudioStreamPlayer)positional.GetChildren(includeInternal:true)[0];
        child.Host=mixer;
        root.AddChild(positional);
        positional.Play();
        root.RemoveChild(positional);
        Check(child.StreamPaused&&positional.Playing&&mixer.Stops==1,"2D internal player pauses with its branch");
        root.AddChild(positional);
        Check(!child.StreamPaused&&mixer.Starts==2,"2D playback resumes without creating another voice");
        positional.QueueFree();tree.Flush();
        Check(mixer.Stops==2&&!positional.Playing,"queue-free also stops the internal voice");
        Console.WriteLine("PASS attached/detached audio lifetime, explicit pause and 2D queue-free");
    }
}
