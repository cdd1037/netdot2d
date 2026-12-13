using System.Buffers.Binary;

namespace Godot;

public abstract class AudioStream(string asset):Resource()
{
    public string Asset {get;}=asset;
    internal byte[]? Payload {get;set;}
    // The packed bytes can be shared by many resources. Keep them out of the
    // file-import helper so scripts never get the shared mutable array.
    internal byte[]? PackedPayload {get;set;}
    internal byte[]? PlaybackPayload=>Payload??PackedPayload;
    public byte[]? GetRuntimePayload()=>Payload;
    public override void Dispose(){base.Dispose();Payload=PackedPayload=null;}
    private protected const int MaxRuntimeAudioBytes=64*1024*1024;
    internal static byte[] ReadBounded(string path)
    {
        using var file=ProjectSettings.OpenPackedResource(path)??File.OpenRead(ProjectSettings.GlobalizePath(path));
        if(file.Length is <1 or >MaxRuntimeAudioBytes)throw new InvalidDataException("audio file exceeds 64 MiB or is empty");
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
    public int MixRate=>SampleRate;
    public enum LoopModeEnum { Disabled,Forward,Pingpong,Backward }
    public LoopModeEnum LoopMode
    {
        get=>Loop?LoopModeEnum.Forward:LoopModeEnum.Disabled;
        set
        {
            if(value is not (LoopModeEnum.Disabled or LoopModeEnum.Forward))throw new NotSupportedException("only forward WAV loops");
            Loop=value==LoopModeEnum.Forward;
        }
    }
    public double GetLength()=>PlaybackPayload is {} bytes?bytes.Length/(2.0*Channels*SampleRate):0;
    public AudioStreamWav Duplicate(bool subresources=false)=>
        new(Asset,SampleRate,Channels,LoopBegin,LoopEnd)
        {
            Payload=Payload is {} bytes?(byte[])bytes.Clone():null,
            PackedPayload=PackedPayload,
            Loop=Loop,
        };
    public static AudioStreamWav LoadFromFile(string path,Collections.Dictionary? options=null)
    {
        byte[] data=ReadBounded(path);
        if(data.Length<12||!data.AsSpan(0,4).SequenceEqual("RIFF"u8)||!data.AsSpan(8,4).SequenceEqual("WAVE"u8))
            throw new InvalidDataException("invalid RIFF/WAVE header");
        int rates=0,channels=0,align=0,bits=0,dataOffset=-1,dataLength=0;
        for(int pos=12;pos<=data.Length-8;)
        {
            var tag=data.AsSpan(pos,4);uint length=BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos+4,4));
            int at=pos+8;
            if(length>(uint)(data.Length-at))throw new InvalidDataException("truncated WAV chunk");
            var chunk=data.AsSpan(at,(int)length);
            if(tag.SequenceEqual("fmt "u8))
            {
                if(length<16||BinaryPrimitives.ReadUInt16LittleEndian(chunk)!=1)
                    throw new NotSupportedException("runtime WAV supports 8-bit or 16-bit integer PCM");
                channels=BinaryPrimitives.ReadUInt16LittleEndian(chunk[2..]);rates=BinaryPrimitives.ReadInt32LittleEndian(chunk[4..]);
                align=BinaryPrimitives.ReadUInt16LittleEndian(chunk[12..]);
                bits=BinaryPrimitives.ReadUInt16LittleEndian(chunk[14..]);
                if(bits is not (8 or 16))throw new NotSupportedException("runtime WAV supports 8-bit or 16-bit integer PCM");
            }
            else if(tag.SequenceEqual("data"u8)&&dataOffset<0){dataOffset=at;dataLength=(int)length;}
            long next=at+length+(length&1);
            if(next>data.Length)break;
            pos=(int)next;
        }
        if(rates is <8000 or >192000||channels is <1 or >2||bits is not (8 or 16)||
            align!=channels*(bits/8)||dataOffset<0||dataLength==0||dataLength%align!=0)
            throw new InvalidDataException("invalid WAV PCM information");
        // Loop positions count source frames, not bytes, and survive widening.
        int frames=dataLength/align,from=Option("edit/loop_begin",0),to=Option("edit/loop_end",frames);
        if(to<0)to=frames;
        int mode=Option("edit/loop_mode",1);
        if(mode is not (0 or 1 or 2))throw new NotSupportedException("only disabled or forward WAV loops");
        if(mode==2&&(from<0||to<=from||to>frames))throw new InvalidDataException("invalid WAV loop points");
        var samples=data.AsSpan(dataOffset,dataLength);
        if(bits==8&&samples.Length>MaxRuntimeAudioBytes/2)
            throw new InvalidDataException("decoded WAV PCM exceeds 64 MiB");
        byte[] pcm;
        if(bits==16)pcm=samples.ToArray();
        else
        {
            // WAV PCM8 is unsigned. Widening is exact and keeps the mixer PCM16-only.
            pcm=new byte[2*samples.Length];
            for(int i=0;i<samples.Length;i++)pcm[2*i+1]=(byte)(samples[i]^0x80);
        }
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
public sealed class AudioStreamMP3(string asset):AudioStream(asset)
{
    public bool Loop {get;set;}
    public double LoopOffset {get;set;}
    public static AudioStreamMP3 LoadFromFile(string path)=>new(path){Payload=ReadBounded(path)};
    public static AudioStreamMP3 LoadFromBuffer(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if(bytes.Length is <1 or >MaxRuntimeAudioBytes)throw new InvalidDataException("audio buffer exceeds 64 MiB or is empty");
        return new(""){Payload=(byte[])bytes.Clone()};
    }
}
public interface IAudioHost
{
    void Play(AudioStreamPlayer node,AudioStream stream,float position,int generation);
    void Stop(AudioStreamPlayer node);
    void PlayGenerator(AudioStreamPlayer node,AudioStreamGeneratorPlayback playback,int generation)
        =>throw new NotSupportedException("generated audio unavailable");
    double GetPlaybackPosition(AudioStreamPlayer node,int generation)=>0;
    double GetTimeSinceLastMix()=>0;
    double GetOutputLatency()=>0;
    bool PlaySubvoice(AudioStreamPlayer node,AudioStream stream,float position,int generation,int limit,string bus,float gain,float pitch)
        =>throw new NotSupportedException("polyphonic mixer unavailable");
    void StopSubvoice(AudioStreamPlayer node,int generation){}
    void SetSubvoiceVolume(AudioStreamPlayer node,int generation,float gain){}
    void SetSubvoicePitch(AudioStreamPlayer node,int generation,float pitch){}
}
public class AudioStreamPlayer:Node
{
    private AudioStream? _stream;
    public AudioStream? Stream
    {
        get=>_stream;
        set{if(!ReferenceEquals(_stream,value)){if(_playback is not null)Stop();_stream=value;}}
    }
    private string _bus="Master";
    public StringName Bus {get=>Volatile.Read(ref _bus);set=>Volatile.Write(ref _bus,value.Value??"Master");}
    private float _db;
    internal float LinearVolume=1,DistanceGain=1;
    public float VolumeDb
    {
        get=>_db;
        set{var gain=DecibelsToGain(value);_db=value;Volatile.Write(ref LinearVolume,gain);}
    }
    public float VolumeLinear
    {
        get=>Volatile.Read(ref LinearVolume);
        set
        {
            if(!float.IsFinite(value)||value<0)throw new ArgumentOutOfRangeException(nameof(value));
            VolumeDb=value==0?float.NegativeInfinity:20*MathF.Log10(value);
        }
    }
    internal static float DecibelsToGain(float value)
    {
        if(float.IsNaN(value)||float.IsPositiveInfinity(value))throw new ArgumentOutOfRangeException(nameof(value));
        return float.IsNegativeInfinity(value)?0:MathF.Pow(10,Math.Clamp(value,-120,24)/20);
    }
    internal static float ValidatePitch(float pitch)=>pitch is >0 and <=16&&float.IsFinite(pitch)?pitch:throw new ArgumentOutOfRangeException(nameof(pitch));
    internal float GainFor(string? bus)=>Gain*AudioServer.GetGain(bus??Volatile.Read(ref _bus));
    public float Gain=>Volatile.Read(ref LinearVolume)*Volatile.Read(ref DistanceGain);
    private readonly HashSet<int> _voices=[];
    private GodotObject? _playback;
    // The mixer only reads flags published by the scene thread; it never walks the scene tree.
    private volatile bool _streamPaused,_detachedPaused,_processStopped;
    // Internal override for the video stream; ordinary voices do not use the game clock.
    private float _videoSpeed=-1; // Sentinel for generators that are not video tracks.
    internal float VideoSpeed {set=>Volatile.Write(ref _videoSpeed,value);}
    internal double GeneratorSpeed
    {
        get{float speed=Volatile.Read(ref _videoSpeed);return speed<0?1:speed*Engine.TimeScale;}
    }
    private int _generation,_maxPolyphony=1;
    public bool Playing=>_playback is not null||_voices.Count!=0;
    public bool StreamPaused {get=>_streamPaused||_detachedPaused||_processStopped;set=>_streamPaused=value;}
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
        if(Stream is AudioStreamPolyphonic polyphonic)
        {
            Stop();EngineHost();_playback=new AudioStreamPlaybackPolyphonic(this,polyphonic.Polyphony);return;
        }
        int generation=NextGeneration();
        if(Stream is AudioStreamGenerator generator)
        {
            if(fromPosition!=0)throw new NotSupportedException("generated audio cannot seek");
            var playback=generator.CreatePlayback();
            try
            {
                Stop();
                EngineHost().PlayGenerator(this,playback,generation);
                _playback=playback;
            }
            catch { playback.Dispose();throw; }
        }
        else EngineHost().Play(this,Stream,fromPosition,generation);
        _voices.Add(generation);
    }
    private int NextGeneration()=>checked(++_generation);
    private IAudioHost EngineHost()=>Host??=GetTree()?.AudioHostFactory?.Invoke()??throw new InvalidOperationException("Audio module unavailable");
    public GodotObject? GetStreamPlayback()=>_playback;
    public float GetPlaybackPosition()=>_voices.Contains(_generation)
        ?(float)(Host?.GetPlaybackPosition(this,_generation)??0):0;
    internal long PlaySubvoice(AudioStreamPlaybackPolyphonic owner,AudioStream stream,float position,float db,float pitch,string bus)
    {
        if(!ReferenceEquals(owner,_playback))return AudioStreamPlaybackPolyphonic.InvalidId;
        ObjectDisposedException.ThrowIf(stream.Disposed,stream);
        if(position<0||!float.IsFinite(position))throw new ArgumentOutOfRangeException(nameof(position));
        int id=NextGeneration();
        if(!EngineHost().PlaySubvoice(this,stream,position,id,owner.Capacity,bus,DecibelsToGain(db),ValidatePitch(pitch)))
            return AudioStreamPlaybackPolyphonic.InvalidId;
        _voices.Add(id);return id;
    }
    internal bool HasSubvoice(AudioStreamPlaybackPolyphonic owner,long id)=>ReferenceEquals(owner,_playback)&&id is >0 and <=int.MaxValue&&_voices.Contains((int)id);
    internal void StopSubvoice(AudioStreamPlaybackPolyphonic owner,long id)
    {if(HasSubvoice(owner,id)){_voices.Remove((int)id);Host?.StopSubvoice(this,(int)id);}}
    internal void SetSubvoiceVolume(AudioStreamPlaybackPolyphonic owner,long id,float db)
    {if(HasSubvoice(owner,id))Host?.SetSubvoiceVolume(this,(int)id,DecibelsToGain(db));}
    internal void SetSubvoicePitch(AudioStreamPlaybackPolyphonic owner,long id,float pitch)
    {if(HasSubvoice(owner,id))Host?.SetSubvoicePitch(this,(int)id,ValidatePitch(pitch));}
    public void Stop()
    {
        var playback=_playback as AudioStreamGeneratorPlayback;
        _playback=null;_voices.Clear();Host?.Stop(this);
        playback?.Dispose();
    }
    public void ForgetVoice(int generation)=>_voices.Remove(generation);
    public void Complete(int generation)
    {
        if(!_voices.Remove(generation)||_playback is AudioStreamPlaybackPolyphonic)return;
        _playback=null;
        Finished?.Invoke();
    }
    internal void RefreshAudioProcessing()=>_processStopped=!CanProcess();
    internal sealed override void OnEnteringTree()
    {
        Tree!.TrackAudioPlayer(this);
        RefreshAudioProcessing();
        _detachedPaused=false;
    }
    internal sealed override void OnLeavingTree()
    {
        _detachedPaused=true;
        Tree!.UntrackAudioPlayer(this);
    }
    internal sealed override void OnNodeFreed()
    {
        if(Playing)Stop();
        // Do not dispose a shared AudioStream, just release the freed node's ownership.
        _stream=null;
        Host=null;
    }
}


/// <summary>2D position and distance attenuation over the existing shared PCM/Vorbis mixer.</summary>
public class AudioStreamPlayer2D : Node2D
{
    private readonly AudioStreamPlayer _player=new();
    public AudioStreamPlayer2D()=>AddChild(_player,@internal:InternalMode.Back);
    public AudioStream? Stream {get=>_player.Stream;set=>_player.Stream=value;}
    public float VolumeDb {get=>_player.VolumeDb;set=>_player.VolumeDb=value;}
    public bool Playing=>_player.Playing;
    public bool StreamPaused {get=>_player.StreamPaused;set=>_player.StreamPaused=value;}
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
        var viewport=GetViewport();
        if(viewport is null||MaxDistance<=0){Volatile.Write(ref _player.DistanceGain,1);return;}
        var center=viewport.CanvasTransform.AffineInverse()*(viewport.GetVisibleRect().Size/2);
        var delta=GlobalPosition-center;
        float ratio=MathF.Sqrt(delta.X*delta.X+delta.Y*delta.Y)/MaxDistance;
        float gain=ratio>=1?0:Attenuation<=0?1:MathF.Pow(1-ratio,Attenuation);
        Volatile.Write(ref _player.DistanceGain,gain);
    }
}
