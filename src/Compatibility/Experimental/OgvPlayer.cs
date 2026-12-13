using NetDot2D.Native;
using Godot;

namespace NetDot2D.Experimental;

/// <summary>Script-created Ogg Theora player for the opt-in native OGV bridge.</summary>
public sealed partial class OgvPlayer : TextureRect
{
    private readonly AudioStreamPlayer _speaker = new();
    private AudioStreamGeneratorPlayback? _pcm;
    private AudioStreamGenerator? _audioStream;
    private ImageTexture? _texture;
    private const int ReadBlocked = -2;
    private NativeReadStream? _reader;
    private nint _decoder;
    private readonly float[] _samples = new float[1024];
    private readonly Vector2[] _stereo = new Vector2[512];
    private int _width, _height, _channels, _audioCapacity;
    private double _time, _nextTime, _lastEnd;
    private bool _hasNextFrame, _videoDone, _audioDone, _paused;

    public OgvPlayer()
    {
        ExpandMode = ExpandModeEnum.IgnoreSize;
        StretchMode = StretchModeEnum.KeepAspectCentered;
        MouseFilter = MouseFilterEnum.Ignore;
        _speaker.VideoSpeed = 1;
        AddChild(_speaker);
    }

    public bool IsPlaying => _decoder != 0;
    internal double PlaybackPosition => IsPlaying ? _time : 0;
    public bool Paused
    {
        get => _paused;
        set { _paused = value; _speaker.StreamPaused = value; }
    }
    private float _speedScale = 1;
    public float SpeedScale
    {
        get => _speedScale;
        set
        {
            if (!float.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(nameof(value));
            _speedScale = value;
            _speaker.VideoSpeed = value;
        }
    }

    public event Action? Finished;
    internal StringName Bus { get => _speaker.Bus; set => _speaker.Bus = value; }
    internal float VolumeDb { get => _speaker.VolumeDb; set => _speaker.VolumeDb = value; }
    internal event Action? FrameSizeChanged;
    private int _bufferingMsec = 160;
    internal int BufferingMsec
    {
        get => _bufferingMsec;
        set => _bufferingMsec = value is >= 1 and <= 2000 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>Play an external .ogv file; pass false to ignore its audio track.</summary>
    public void Play(string path, bool audio = true)
    {
        if (!IsInsideTree()) throw new InvalidOperationException("Add the OGV player to the scene before playing.");
        var region = ProjectSettings.PackedResourceSlice(path);
        Stop();
        try
        {
            int rate;
            try
            {
                if (region is {} entry)
                    _decoder = OgvNative.s2_ogv_open_slice(entry.Path, entry.Offset, entry.Length, audio ? 1 : 0,
                        out _width, out _height, out rate, out _channels);
                else if (ProjectSettings.OpenPackedResource(path) is {} resource)
                {
                    _reader = new NativeReadStream(resource);
                    _decoder = OgvNative.OpenReader(_reader, audio ? 1 : 0, out _width, out _height, out rate, out _channels);
                }
                else
                    _decoder = OgvNative.s2_ogv_open_v2(Path.GetFullPath(ProjectSettings.GlobalizePath(path)), audio ? 1 : 0,
                        out _width, out _height, out rate, out _channels);
            }
            catch (EntryPointNotFoundException error)
            {
                string message = _reader is null
                    ? "Rebuild the native bridge with NETDOT2D_OGV=ON for this OGV player."
                    : "The embedded pack needs a NetDot2D native bridge with OGV stream support.";
                throw new NotSupportedException(message, error);
            }
            if (_decoder == 0) throw new InvalidDataException("Could not open Ogg Theora/Vorbis video: " + path);
            ReadNextFrame();
            if (_videoDone) throw new InvalidDataException("OGV has no video frames.");
            if (_hasNextFrame)
            {
                PresentFrame();
                ReadNextFrame();
            }
            _audioDone = _channels == 0;
            if (!_audioDone)
            {
                _audioStream = new AudioStreamGenerator { MixRate = rate, BufferLength = BufferingMsec / 1000f };
                _speaker.Stream = _audioStream;
                _speaker.Play();
                _pcm = (AudioStreamGeneratorPlayback)_speaker.GetStreamPlayback()!;
                _audioCapacity = _pcm.GetFramesAvailable();
                FillAudio();
            }
        }
        catch { Stop(); throw; }
    }

    public void Stop()
    {
        ClosePlayback();
        if (Texture is not null) { Texture = null; FrameSizeChanged?.Invoke(); }
        _texture?.Dispose();
        _texture = null;
    }

    public override void _ExitTree() => Stop();

    public override void _Process(double delta)
    {
        if (_decoder == 0 || _paused || _speaker.GeneratorSpeed == 0) return;
        try
        {
            _time += delta * _speedScale;
            bool audioBlocked = FillAudio();
            if (!_hasNextFrame && !_videoDone) ReadNextFrame();
            for (int n = 0; n < 8 && _hasNextFrame && _nextTime <= _time + 1e-9; n++)
            {
                PresentFrame();
                ReadNextFrame();
            }
            if (audioBlocked) FillAudio(); // Video may have freed room for more Ogg pages.
            if (_videoDone && _texture is null) throw new InvalidDataException("OGV has no video frames.");
            if (_videoDone && _time >= _lastEnd && (_pcm is null ||
                (_audioDone && _pcm.GetFramesAvailable() == _audioCapacity)))
            {
                ClosePlayback(); // Retain the final frame until Stop(), replay or tree exit.
                Finished?.Invoke();
            }
        }
        catch { Stop(); throw; }
    }

    private unsafe void PresentFrame()
    {
        bool first = _texture is null;
        var texture = _texture ??= ImageTexture.CreateWritableRgba(_width, _height);
        Span<byte> rgba = texture.GetWritableRgba();
        fixed (byte* pixels = rgba)
            if (OgvNative.s2_ogv_rgba(_decoder, pixels, rgba.Length) == 0)
                throw new InvalidDataException("Could not convert Theora frame.");
        if (first) { Texture = texture; FrameSizeChanged?.Invoke(); }
        else texture.PublishRgba();
    }

    private void ReadNextFrame()
    {
        int status = OgvNative.s2_ogv_next(_decoder, out _nextTime, out double duration);
        _hasNextFrame = status > 0;
        if (status == ReadBlocked) return;
        if (status < 0) throw new InvalidDataException("Truncated or invalid Theora packet stream.");
        _videoDone = status == 0;
        if (_hasNextFrame) _lastEnd = _nextTime + duration;
    }

    // Returns true if the shared demux is waiting for the video queue to drain.
    private unsafe bool FillAudio()
    {
        if (_pcm is null || _audioDone) return false;
        int free = _pcm.GetFramesAvailable();
        while (free > 0)
        {
            int count;
            fixed (float* samples = _samples)
                count = OgvNative.s2_ogv_read_audio(_decoder, samples, Math.Min(free, _stereo.Length));
            if (count == ReadBlocked) return true;
            if (count < 0) throw new InvalidDataException("Truncated or invalid OGV Vorbis audio.");
            if (count == 0) { _audioDone = true; break; }
            free -= count;
            for (int i = 0; i < count; i++)
                _stereo[i] = _channels == 1 ? new(_samples[i], _samples[i]) : new(_samples[2*i], _samples[2*i+1]);
            if (!_pcm.PushBuffer(_stereo.AsSpan(0, count)))
                throw new InvalidOperationException("OGV audio buffer was closed while filling.");
        }
        return false;
    }

    private void ClosePlayback()
    {
        _speaker.Stop();
        _speaker.Stream = null;
        _audioStream?.Dispose();
        _audioStream = null;
        _pcm = null;
        if (_decoder != 0) OgvNative.s2_ogv_close(_decoder);
        _reader?.Dispose();
        _reader = null;
        _decoder = 0;
        _hasNextFrame = _videoDone = _audioDone = false;
        _time = _nextTime = _lastEnd = 0;
    }
}
