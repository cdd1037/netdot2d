namespace Godot;

public abstract class AudioStream(string asset)
{
    public string Asset {get;}=asset;
}
public sealed class AudioStreamWav(string asset,int sampleRate,int channels,int loopBegin,int loopEnd):AudioStream(asset)
{
    public int SampleRate {get;}=sampleRate;
    public int Channels {get;}=channels;
    public int LoopBegin {get;set;}=loopBegin;
    public int LoopEnd {get;set;}=loopEnd;
    public bool Loop {get;set;}
}
public sealed class AudioStreamOggVorbis(string asset):AudioStream(asset)
{
    public bool Loop {get;set;}
    public double LoopOffset {get;set;}
}
public interface IAudioHost
{
    void Play(AudioStreamPlayer node,AudioStream stream,float position,int generation);
    void Stop(AudioStreamPlayer node);
}
public class AudioStreamPlayer:Node
{
    public AudioStream? Stream {get;set;}
    private float _db;
    internal float LinearVolume=1;
    public float VolumeDb
    {
        get=>_db;
        set{if(!float.IsFinite(value))throw new ArgumentOutOfRangeException(nameof(value));_db=value;
            Volatile.Write(ref LinearVolume,MathF.Pow(10,Math.Clamp(value,-120,24)/20));}
    }
    public float Gain=>Volatile.Read(ref LinearVolume);
    private volatile bool _playing;
    private int _generation;
    public bool Playing=>_playing;
    public event Action? Finished;
    public IAudioHost? Host {get;set;}
    public void Play(float fromPosition=0)
    {
        if(Stream is null)return;
        ArgumentOutOfRangeException.ThrowIfNegative(fromPosition);
        if(!float.IsFinite(fromPosition))throw new ArgumentOutOfRangeException(nameof(fromPosition));
        int generation=++_generation;
        (Host??throw new InvalidOperationException("Audio module unavailable")).Play(this,Stream,fromPosition,generation);
        _playing=true;
    }
    public void Stop(){++_generation;_playing=false;Host?.Stop(this);}
    public void Complete(int generation){if(_generation==generation){_playing=false;Finished?.Invoke();}}
    public override void _ExitTree()=>Stop();
}
