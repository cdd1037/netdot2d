using System.Buffers.Binary;

namespace Godot;

public abstract class AudioStream(string asset):GodotObject,IDisposable
{
    public string Asset {get;}=asset;
    internal byte[]? Payload {get;set;}
    public bool Disposed {get;private set;}
    public byte[]? GetRuntimePayload()=>Payload;
    public virtual void Dispose(){Disposed=true;Payload=null;}
    internal static byte[] ReadBounded(string path)
    {
        using var file=File.OpenRead(ProjectSettings.GlobalizePath(path));
        if(file.Length is <1 or >67108864)throw new InvalidDataException("audio file exceeds 64 MiB or is empty");
        var data=new byte[(int)file.Length];file.ReadExactly(data);return data;
    }
}
public sealed class AudioStreamWav(string asset,int sampleRate,int channels,int loopBegin,int loopEnd):AudioStream(asset)
{
    public int SampleRate {get;}=sampleRate;
    public int Channels {get;}=channels;
    public int LoopBegin {get;set;}=loopBegin;
    public int LoopEnd {get;set;}=loopEnd;
    public bool Loop {get;set;}
    public static AudioStreamWav LoadFromFile(string path,Collections.Dictionary? options=null)
    {
        byte[] data=ReadBounded(path);
        if(data.Length<12||!data.AsSpan(0,4).SequenceEqual("RIFF"u8)||!data.AsSpan(8,4).SequenceEqual("WAVE"u8))
            throw new InvalidDataException("invalid RIFF/WAVE header");
        int rates=0,channels=0,align=0;byte[]? pcm=null;
        for(int pos=12;pos<=data.Length-8;)
        {
            var tag=data.AsSpan(pos,4);uint length=BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos+4,4));
            int at=pos+8;
            if(length>(uint)(data.Length-at))throw new InvalidDataException("truncated WAV chunk");
            var chunk=data.AsSpan(at,(int)length);
            if(tag.SequenceEqual("fmt "u8))
            {
                if(length<16||BinaryPrimitives.ReadUInt16LittleEndian(chunk)!=1||
                    BinaryPrimitives.ReadUInt16LittleEndian(chunk[14..])!=16)
                    throw new NotSupportedException("runtime WAV supports PCM16 mono/stereo");
                channels=BinaryPrimitives.ReadUInt16LittleEndian(chunk[2..]);rates=BinaryPrimitives.ReadInt32LittleEndian(chunk[4..]);
                align=BinaryPrimitives.ReadUInt16LittleEndian(chunk[12..]);
            }
            else if(tag.SequenceEqual("data"u8)&&pcm is null)pcm=chunk.ToArray();
            long next=at+length+(length&1);
            if(next>data.Length)break;
            pos=(int)next;
        }
        if(rates is <8000 or >192000||channels is <1 or >2||align!=channels*2||pcm is not {Length:>0}||pcm.Length%align!=0)
            throw new InvalidDataException("invalid WAV PCM information");
        int frames=pcm.Length/align,from=Option("edit/loop_begin",0),to=Option("edit/loop_end",frames);
        if(to<0)to=frames;
        int mode=Option("edit/loop_mode",1);
        if(mode is not (0 or 1 or 2))throw new NotSupportedException("only disabled or forward WAV loops");
        if(mode==2&&(from<0||to<=from||to>frames))throw new InvalidDataException("invalid WAV loop points");
        return new(path,rates,channels,from,to){Payload=pcm,Loop=mode==2};
        int Option(string key,int otherwise)=>options?.TryGetValue(key,out var value)==true?value.AsInt32():otherwise;
    }
}
public sealed class AudioStreamOggVorbis(string asset):AudioStream(asset)
{
    public bool Loop {get;set;}
    public double LoopOffset {get;set;}
    public static AudioStreamOggVorbis LoadFromFile(string path)
    {
        byte[] data=ReadBounded(path);
        if(data.Length<35||!data.AsSpan(0,4).SequenceEqual("OggS"u8))throw new InvalidDataException("invalid Ogg header");
        int head=27+data[26];
        if(head+7>data.Length||!data.AsSpan(head,7).SequenceEqual("\u0001vorbis"u8))
            throw new NotSupportedException("Ogg stream must contain Vorbis audio");
        return new(path){Payload=data};
    }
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
    internal float LinearVolume=1,DistanceGain=1;
    public float VolumeDb
    {
        get=>_db;
        set{if(float.IsNaN(value)||float.IsPositiveInfinity(value))throw new ArgumentOutOfRangeException(nameof(value));_db=value;
            Volatile.Write(ref LinearVolume,float.IsNegativeInfinity(value)?0:MathF.Pow(10,Math.Clamp(value,-120,24)/20));}
    }
    public float Gain=>Volatile.Read(ref LinearVolume)*Volatile.Read(ref DistanceGain);
    private readonly HashSet<int> _voices=[];
    private volatile bool _streamPaused;
    private int _generation,_maxPolyphony=1;
    public bool Playing=>_voices.Count!=0;
    public bool StreamPaused {get=>_streamPaused;set=>_streamPaused=value;}
    public int MaxPolyphony
    {
        get=>_maxPolyphony;
        set{if(value is <1 or >64)throw new ArgumentOutOfRangeException(nameof(value));_maxPolyphony=value;}
    }
    public event Action? Finished;
    public IAudioHost? Host {get;set;}
    public void Play(float fromPosition=0)
    {
        if(Stream is null)return;
        ObjectDisposedException.ThrowIf(Stream.Disposed,Stream);
        ArgumentOutOfRangeException.ThrowIfNegative(fromPosition);
        if(!float.IsFinite(fromPosition))throw new ArgumentOutOfRangeException(nameof(fromPosition));
        int generation=++_generation;
        (Host??=GetTree()?.AudioHostFactory?.Invoke()??throw new InvalidOperationException("Audio module unavailable")).Play(this,Stream,fromPosition,generation);
        _voices.Add(generation);
    }
    public void Stop(){++_generation;_voices.Clear();Host?.Stop(this);}
    public void ForgetVoice(int generation)=>_voices.Remove(generation);
    public void Complete(int generation){if(_voices.Remove(generation))Finished?.Invoke();}
    public override void _ExitTree()=>Stop();
}


/// <summary>2D position and distance attenuation over the existing shared PCM/Vorbis mixer.</summary>
public class AudioStreamPlayer2D : Node2D
{
    private readonly AudioStreamPlayer _player=new();
    public AudioStreamPlayer2D()=>AddChild(_player,@internal:InternalMode.Back);
    public AudioStream? Stream {get=>_player.Stream;set=>_player.Stream=value;}
    public float VolumeDb {get=>_player.VolumeDb;set=>_player.VolumeDb=value;}
    public bool Playing=>_player.Playing;
    private float _maxDistance=2000,_attenuation=1;
    public float MaxDistance {get=>_maxDistance;set=>_maxDistance=Nonnegative(value);}
    public float Attenuation {get=>_attenuation;set=>_attenuation=Nonnegative(value);}
    private static float Nonnegative(float value)=>float.IsFinite(value)&&value>=0?value:throw new ArgumentOutOfRangeException(nameof(value));
    public event Action? Finished {add=>_player.Finished+=value;remove=>_player.Finished-=value;}
    public void Play(float fromPosition=0){UpdateDistance();_player.Play(fromPosition);}
    public void Stop()=>_player.Stop();
    public override void _Process(double delta){if(Playing)UpdateDistance();}
    private void UpdateDistance()
    {
        var tree=GetTree();
        if(tree is null||MaxDistance<=0){Volatile.Write(ref _player.DistanceGain,1);return;}
        var center=tree.CanvasTransform.AffineInverse()*(tree.ViewportSize/2);
        var delta=GlobalPosition-center;
        float ratio=MathF.Sqrt(delta.X*delta.X+delta.Y*delta.Y)/MaxDistance;
        float gain=ratio>=1?0:Attenuation<=0?1:MathF.Pow(1-ratio,Attenuation);
        Volatile.Write(ref _player.DistanceGain,gain);
    }
}
