namespace Godot;

public sealed class AudioStreamPolyphonic:AudioStream
{
    public AudioStreamPolyphonic():base(""){}
    private int _polyphony=32;
    public int Polyphony
    {
        get=>_polyphony;
        set{if(value is <1 or >64)throw new ArgumentOutOfRangeException(nameof(value));_polyphony=value;}
    }
}

public sealed class AudioStreamPlaybackPolyphonic:GodotObject
{
    public const long InvalidId=-1;
    private readonly AudioStreamPlayer _player;
    internal int Capacity {get;}
    internal AudioStreamPlaybackPolyphonic(AudioStreamPlayer player,int capacity){_player=player;Capacity=capacity;}
    public long PlayStream(AudioStream stream,float fromOffset=0,float volumeDb=0,float pitchScale=1,
        AudioServer.PlaybackType playbackType=AudioServer.PlaybackType.Default,StringName bus=default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if(stream is AudioStreamPolyphonic)throw new NotSupportedException("nested polyphonic streams are unsupported");
        if(playbackType==AudioServer.PlaybackType.Sample)throw new NotSupportedException("sample backend unavailable");
        return _player.PlaySubvoice(this,stream,fromOffset,volumeDb,pitchScale,bus.Value??"Master");
    }
    public bool IsStreamPlaying(long stream)=>_player.HasSubvoice(this,stream);
    public void StopStream(long stream)=>_player.StopSubvoice(this,stream);
    public void SetStreamVolume(long stream,float volumeDb)=>_player.SetSubvoiceVolume(this,stream,volumeDb);
    public void SetStreamPitchScale(long stream,float pitchScale)=>_player.SetSubvoicePitch(this,stream,pitchScale);
}
