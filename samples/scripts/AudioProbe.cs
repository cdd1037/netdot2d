using Godot;
namespace Demo;
public partial class AudioProbe : Node2D
{
    public override void _Ready()
    {
        var a=GetNode<AudioStreamPlayer>("One");
        var b=GetNode<AudioStreamPlayer>("Two");
        var music=GetNode<AudioStreamPlayer>("Music");
        a.Finished+=()=>GD.Print("AUDIO_TRACE finished One");
        b.Finished+=()=>GD.Print("AUDIO_TRACE finished Two");
        music.Finished+=()=>GD.Print("AUDIO_TRACE unexpected Music end");
        ((AudioStreamOggVorbis)music.Stream!).Loop=true;
        ((AudioStreamOggVorbis)music.Stream!).LoopOffset=0.02;
        music.Play();a.Play();b.Play();
        var cut=GetNode<AudioStreamPlayer>("Cut");
        cut.Finished+=()=>GD.Print("AUDIO_TRACE unexpected Cut end");
        cut.Play();cut.Stop();
        GD.Print("AUDIO_TRACE start two sounds and music");
    }
}
