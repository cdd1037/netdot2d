using NetDot2D.Experimental;

namespace Godot;

public abstract class VideoStream : Resource
{
    private string _file = "";
    public string File
    {
        get => _file;
        set { if (value != _file) { _file = value; PackedFile = null; } }
    }
    internal string? PackedFile { get; set; }
}

public class VideoStreamTheora : VideoStream { }

public class VideoStreamPlayer : Control
{
    private readonly OgvPlayer _player = new();
    private VideoStream? _stream;
    private bool _expand;
    public VideoStreamPlayer()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        BufferingMsec = 500;
        _player.StretchMode = TextureRect.StretchModeEnum.Keep;
        _player.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_player, @internal: InternalMode.Front);
        Ready += () => { if (Autoplay && !IsPlaying()) Play(); };
        _player.Finished += () =>
        {
            if (Loop && Stream is not null) Play();
            else Finished?.Invoke();
        };
        _player.FrameSizeChanged += InvalidateLayout;
    }

    public VideoStream? Stream
    {
        get => _stream;
        set { if (!ReferenceEquals(value, _stream)) { Stop(); _stream = value; } }
    }
    public int AudioTrack
    {
        get => 0;
        set { if (value != 0) throw new NotSupportedException("Only the first video audio track is supported."); }
    }
    public int BufferingMsec
    {
        get => _player.BufferingMsec;
        set => _player.BufferingMsec = value;
    }
    public bool Autoplay { get; set; }
    public bool Loop { get; set; }
    public float SpeedScale { get => _player.SpeedScale; set => _player.SpeedScale = value; }
    public bool Paused { get => _player.Paused; set => _player.Paused = value; }
    public StringName Bus { get => _player.Bus; set => _player.Bus = value; }
    public float VolumeDb { get => _player.VolumeDb; set => _player.VolumeDb = value; }
    public float Volume
    {
        get => MathF.Pow(10, VolumeDb / 20);
        set { if (!float.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(nameof(value)); VolumeDb = 20 * MathF.Log10(value); }
    }
    public bool Expand
    {
        get => _expand;
        set
        {
            if (_expand == value) return;
            _expand = value;
            _player.StretchMode = value ? TextureRect.StretchModeEnum.Scale : TextureRect.StretchModeEnum.Keep;
            InvalidateLayout();
        }
    }
    internal override Vector2 Intrinsic => !Expand && GetVideoTexture() is {} texture ? texture.GetSize() : default;
    public event Action? Finished;
    public bool IsPlaying() => _player.IsPlaying;
    public double StreamPosition => _player.PlaybackPosition;
    public string GetStreamName() => Stream is null ? "<No Stream>" : Path.GetFileName(Stream.File);
    public Texture2D? GetVideoTexture() => _player.Texture;
    public void Play()
    {
        if (Stream is null) return;
        ObjectDisposedException.ThrowIf(Stream.Disposed, Stream);
        if (Stream is not VideoStreamTheora)
            throw new NotSupportedException("Only VideoStreamTheora is supported.");
        _player.Play(Stream.PackedFile ?? Stream.File);
    }
    public void Stop() => _player.Stop();
}
