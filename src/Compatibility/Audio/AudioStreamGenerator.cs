namespace Godot;

public sealed class AudioStreamGenerator : AudioStream
{
    public AudioStreamGenerator() : base("") { }

    public float MixRate { get; set; } = 44100;
    public float BufferLength { get; set; } = 0.5f;

    internal AudioStreamGeneratorPlayback CreatePlayback()
    {
        if (MixRate is not (>= 8000 and <= 192000))
            throw new ArgumentOutOfRangeException(nameof(MixRate));
        int rate = (int)MathF.Round(MixRate);
        double frames = Math.Ceiling((double)BufferLength * rate);
        if (!(frames >= 1 && frames <= MaxRuntimeAudioBytes / (2 * sizeof(float))))
            throw new ArgumentOutOfRangeException(nameof(BufferLength));
        return new AudioStreamGeneratorPlayback(rate, (int)frames);
    }
}

public sealed class AudioStreamGeneratorPlayback : GodotObject, IDisposable
{
    private readonly object _gate = new();
    private Vector2[] _buffer;
    private int _read, _count;
    internal int MixRate { get; }

    internal AudioStreamGeneratorPlayback(int rate, int capacity)
    {
        MixRate = rate;
        _buffer = new Vector2[capacity];
    }

    public int GetFramesAvailable()
    {
        lock (_gate) return _buffer.Length - _count;
    }

    public bool CanPushBuffer(int amount)
    {
        lock(_gate) return amount>=0&&_buffer.Length>0&&amount<=_buffer.Length-_count;
    }

    public bool PushBuffer(ReadOnlySpan<Vector2> frames)
    {
        lock (_gate)
        {
            if (_buffer.Length == 0 || frames.Length > _buffer.Length - _count) return false;
            int write = (_read + _count) % _buffer.Length;
            int tail = Math.Min(frames.Length, _buffer.Length - write);
            frames[..tail].CopyTo(_buffer.AsSpan(write));
            frames[tail..].CopyTo(_buffer);
            _count += frames.Length;
            return true;
        }
    }

    internal bool ReadFrame(out float left, out float right)
    {
        lock (_gate)
        {
            left = right = 0;
            if (_buffer.Length == 0) return false;
            if (_count == 0) return true;
            var frame = _buffer[_read];
            _read = (_read + 1) % _buffer.Length;
            _count--;
            left = frame.X;
            right = frame.Y;
            return true;
        }
    }

    // Consume unused input in bulk when downsampling at high playback speeds.
    internal void SkipFrames(double frames)
    {
        lock (_gate)
        {
            int skip = (int)Math.Min(frames, _count);
            if (skip == 0) return;
            _read = (_read + skip) % _buffer.Length;
            _count -= skip;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _buffer = [];
            _count = _read = 0;
        }
    }
}
