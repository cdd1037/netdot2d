#if NETDOT2D_AUDIO
using Godot;
using NetDot2D.Pack;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NetDot2D.Runtime;
internal static unsafe partial class AudioNative
{
    private const string Lib="netdot2d";
    [LibraryImport(Lib)] internal static partial nint s2_audio_open();
    [LibraryImport(Lib)] internal static partial nint s2_audio_error();
    [LibraryImport(Lib)] internal static partial nint s2_audio_driver();
    [LibraryImport(Lib)] internal static partial int s2_audio_queued(nint stream);
    [LibraryImport(Lib)] internal static partial double s2_audio_device_buffer_time(nint stream);
    [LibraryImport(Lib)] internal static partial int s2_audio_put(nint stream,float* data,int frames);
    [LibraryImport(Lib)] internal static partial void s2_audio_close(nint stream);
    [LibraryImport(Lib)] internal static partial nint s2_vorbis_open(byte* src,int size,out int rate,out int channels,out int frames);
    [LibraryImport(Lib)] internal static partial int s2_vorbis_read(nint decoder,float* output,int channels,int frames);
    [LibraryImport(Lib)] internal static partial int s2_vorbis_seek(nint decoder,uint frame);
    [LibraryImport(Lib)] internal static partial void s2_vorbis_close(nint decoder);
    internal static IOException Error(string step)=>new($"SDL audio {step}: {Gpu.String(s2_audio_error())}");
}

internal sealed unsafe class AudioHost : IAudioHost,IDisposable
{
    private const int Rate=48000, Frames=480;
    private readonly nint _stream;
    private readonly string _dir;
    private readonly List<Voice> _voices=[];
    private readonly Dictionary<string,byte[]> _bytes=new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<(AudioStreamPlayer Node,int Generation)> _finished=new();
    private readonly object _gate=new();
    private readonly float[] _mix=new float[Frames*2];
    private readonly double _deviceBufferTime;
    private long _lastMix;
    private int _queuedAtMix;
    private volatile bool _running;
    private Thread? _thread;
    private Exception? _workerError;
    public AudioHost(string dir)
    {
        _dir=dir;
        _stream=AudioNative.s2_audio_open();
        if(_stream==0)throw AudioNative.Error("open");
        _deviceBufferTime=AudioNative.s2_audio_device_buffer_time(_stream);
        Console.WriteLine($"AUDIO {DriverName.ToLowerInvariant()} 48000 stereo");
    }
    public string DriverName=>Gpu.String(AudioNative.s2_audio_driver()) switch {"dummy"=>"Dummy",var driver=>driver};
    public double GetTimeSinceLastMix()
    {
        long timestamp=Volatile.Read(ref _lastMix);
        return timestamp==0?0:Stopwatch.GetElapsedTime(timestamp).TotalSeconds;
    }
    public double GetOutputLatency()=>_deviceBufferTime+Volatile.Read(ref _queuedAtMix)/(Rate*2.0*sizeof(float));
    public void Bind(AudioStreamPlayer node,AudioRecord r)
    {
        node.Host=this;node.VolumeDb=r.VolumeDb;node.Bus=r.Bus;
        if(r.Polyphony!=0)
        {
            if(r.Asset is not null||r.Codec is not null||r.Polyphony is <1 or >64)throw new InvalidDataException("invalid polyphonic audio metadata");
            node.Stream=new AudioStreamPolyphonic{Polyphony=r.Polyphony};return;
        }
        if(r.Asset is null)return;
        string ext=r.Codec switch {"pcm16"=>".pcm16","ogg"=>".ogg","mp3"=>".mp3",_=>throw new InvalidDataException("unknown audio codec")};
        if(r.Asset.Length!=64+ext.Length||!r.Asset.EndsWith(ext,StringComparison.Ordinal)||
            r.Asset[..64].Any(c=>!char.IsAsciiHexDigitLower(c)))throw new InvalidDataException("invalid audio asset path");
        if(!_bytes.ContainsKey(r.Asset))_bytes.Add(r.Asset,File.ReadAllBytes(Path.Combine(_dir,"audio",r.Asset)));
        node.Stream=r.Codec switch
        {
            "pcm16"=>new AudioStreamWav(r.Asset,r.Rate,r.Channels,r.LoopBegin,r.LoopEnd){Loop=r.Loop},
            "mp3"=>new AudioStreamMP3(r.Asset){Loop=r.Loop,LoopOffset=r.LoopOffset},
            _=>new AudioStreamOggVorbis(r.Asset){Loop=r.Loop,LoopOffset=r.LoopOffset}
        };
    }
    public void Play(AudioStreamPlayer node,AudioStream stream,float position,int generation)
    {
        lock(_gate)
            if(_voices.Count>=64&&_voices.Count(v=>ReferenceEquals(v.Node,node))<node.MaxPolyphony)
                throw new InvalidOperationException("voice budget exceeded");
        // Decoder setup can seek/scan an entire MP3; never make the output worker wait for it.
        AddVoice(new Voice(node,stream,AudioBytes(stream),position,generation));
    }
    public void PlayGenerator(AudioStreamPlayer node,AudioStreamGeneratorPlayback playback,int generation)
        =>AddVoice(new Voice(node,playback,generation));
    private void AddVoice(Voice voice)
    {
        var node=voice.Node;
        lock(_gate)
        {
            int existing=_voices.Count(v=>ReferenceEquals(v.Node,node));
            if(_voices.Count>=64&&existing<node.MaxPolyphony)
            {voice.Dispose();throw new InvalidOperationException("voice budget exceeded");}
            while(existing>=node.MaxPolyphony)
            {
                int oldest=_voices.FindIndex(v=>ReferenceEquals(v.Node,node));
                node.ForgetVoice(_voices[oldest].Generation);
                Remove(oldest);existing--;
            }
            _voices.Add(voice);
        }
    }
    private byte[] AudioBytes(AudioStream stream)=>stream.GetRuntimePayload()??
        (_bytes.TryGetValue(stream.Asset,out var bytes)?bytes:throw new InvalidDataException("audio resource not exported"));
    public bool PlaySubvoice(AudioStreamPlayer node,AudioStream stream,float position,int generation,int limit,string bus,float gain,float pitch)
    {
        bool HasSlot()=>_voices.Count<64&&_voices.Count(v=>ReferenceEquals(v.Node,node))<limit;
        lock(_gate)if(!HasSlot())return false;
        var voice=new Voice(node,stream,AudioBytes(stream),position,generation){Bus=bus,Gain=gain,Pitch=pitch};
        lock(_gate)if(HasSlot()){_voices.Add(voice);return true;}
        voice.Dispose();return false;
    }
    public void StopSubvoice(AudioStreamPlayer node,int generation)
    {
        lock(_gate)
        {
            int index=_voices.FindIndex(v=>ReferenceEquals(v.Node,node)&&v.Generation==generation);
            if(index>=0)Remove(index);
        }
    }
    public void SetSubvoiceVolume(AudioStreamPlayer node,int generation,float gain)
    {lock(_gate)if(_voices.Find(v=>ReferenceEquals(v.Node,node)&&v.Generation==generation) is {} voice)voice.Gain=gain;}
    public void SetSubvoicePitch(AudioStreamPlayer node,int generation,float pitch)
    {lock(_gate)if(_voices.Find(v=>ReferenceEquals(v.Node,node)&&v.Generation==generation) is {} voice)voice.Pitch=pitch;}
    public void Stop(AudioStreamPlayer node)
    {
        lock(_gate)
            for(int i=_voices.Count-1;i>=0;i--)if(ReferenceEquals(node,_voices[i].Node))Remove(i);
    }
    private void Remove(int index){_voices[index].Dispose();_voices.RemoveAt(index);}
    public void PumpSignals()
    {
        if(Volatile.Read(ref _workerError) is {} err)throw new IOException("Audio worker stopped",err);
        while(_finished.TryDequeue(out var n))n.Node.Complete(n.Generation);
    }
    public void Start()
    {
        if(_thread is not null)return;
        _running=true;
        _thread=new Thread(Work){IsBackground=true,Name="NetDot2D Audio"};_thread.Start();
    }
    private void Work()
    {
        try
        {
            while(_running)
            {
                int queued=AudioNative.s2_audio_queued(_stream);
                if(queued<0)throw AudioNative.Error("queued");
                if(queued<Frames*2*sizeof(float)*3)Fill();
                else Thread.Sleep(2);
            }
        }
        catch(Exception e){Volatile.Write(ref _workerError,e);}
    }
    private void Fill()
    {
        Array.Clear(_mix);
        lock(_gate)
        {
            for(int j=_voices.Count-1;j>=0;j--)
            {
                var v=_voices[j];
                if(v.Node.StreamPaused&&!v.Done)continue;
                float gain=v.Node.GainFor(v.Bus)*v.Gain;
                for(int i=0;i<Frames;i++)
                {
                    if(!v.Frame(out float l,out float r))break;
                    _mix[2*i]+=l*gain;_mix[2*i+1]+=r*gain;
                }
                if(v.Done){_finished.Enqueue((v.Node,v.Generation));Remove(j);}
            }
        }
        for(int i=0;i<_mix.Length;i++)_mix[i]=Math.Clamp(_mix[i],-1f,1f);
        fixed(float* p=_mix)if(AudioNative.s2_audio_put(_stream,p,Frames)==0)throw AudioNative.Error("put");
        int queued=AudioNative.s2_audio_queued(_stream);
        if(queued<0)throw AudioNative.Error("queued");
        Volatile.Write(ref _queuedAtMix,queued);
        Volatile.Write(ref _lastMix,Stopwatch.GetTimestamp());
    }
    public void Capture(string path)
    {
        using(var f=File.Create(path))
            for(int i=0;i<32;i++){Fill();f.Write(MemoryMarshal.AsBytes(_mix.AsSpan()));PumpSignals();}
        int queued=AudioNative.s2_audio_queued(_stream);
        var until=DateTime.UtcNow.AddSeconds(2);
        while(AudioNative.s2_audio_queued(_stream)>0&&DateTime.UtcNow<until)Thread.Sleep(4);
        if(AudioNative.s2_audio_queued(_stream)!=0)throw AudioNative.Error("drain");
        Console.WriteLine($"AUDIO drained queued={queued} frames={Frames*32} active={_voices.Count}");
    }
    public void Dispose()
    {
        _running=false;_thread?.Join();
        foreach(var v in _voices)v.Dispose();
        AudioNative.s2_audio_close(_stream);
    }

    private sealed class Voice : IDisposable
    {
        public AudioStreamPlayer Node {get;}
        public int Generation {get;}
        public string? Bus {get;init;}
        public float Gain=1,Pitch=1;
        public bool Done=>!_current;
        private readonly byte[] _raw=[];
        private readonly int _channels,_rate,_total,_loopStart,_loopEnd;
        private readonly bool _loop;
        private readonly nint _vorbis;
        private readonly Mp3Decoder? _mp3;
        private readonly AudioStreamGeneratorPlayback? _generator;
        private readonly float[]? _decoded;
        private int _decodeCursor,_decodeCount,_cursor;
        private float _l,_r,_nextL,_nextR;
        private bool _current,_next;
        private double _phase;
        public Voice(AudioStreamPlayer node,AudioStreamGeneratorPlayback playback,int generation)
        {
            Node=node;Generation=generation;_generator=playback;_rate=playback.MixRate;
            _current=Read(out _l,out _r);_next=_current&&Read(out _nextL,out _nextR);
        }
        public Voice(AudioStreamPlayer node,AudioStream source,byte[] bytes,float position,int generation)
        {
            Node=node;_raw=bytes;Generation=generation;
            try
            {
                switch(source)
                {
                    case AudioStreamWav wav:
                        _rate=wav.SampleRate;_channels=wav.Channels;
                        if(_channels is <1 or >2 || bytes.Length%(2*_channels)!=0)
                            throw new InvalidDataException("invalid PCM metadata");
                        _total=bytes.Length/(2*_channels);
                        _loop=wav.Loop;_loopStart=wav.LoopBegin;_loopEnd=wav.LoopEnd;
                        break;
                    case AudioStreamOggVorbis ogg:
                        fixed(byte* p=bytes)_vorbis=AudioNative.s2_vorbis_open(p,bytes.Length,out _rate,out _channels,out _total);
                        if(_vorbis==0)throw AudioNative.Error("Vorbis open");
                        _loop=ogg.Loop;_loopStart=ToFrame(ogg.LoopOffset,_rate);_loopEnd=_total;
                        if(_channels is <1 or >2)throw new InvalidDataException("only mono/stereo Vorbis");
                        _decoded=new float[512*_channels];
                        break;
                    case AudioStreamMP3 mp3:
                        _mp3=new Mp3Decoder(bytes,out _rate,out _channels,out _total);
                        _loop=mp3.Loop;_loopStart=ToFrame(mp3.LoopOffset,_rate);_loopEnd=_total;
                        _decoded=new float[512*_channels];
                        break;
                    default:throw new InvalidDataException("unknown stream type");
                }
                if(_rate is <8000 or >192000 || _total<=0 ||
                   (_loop&&(_loopStart<0||_loopEnd<=_loopStart||_loopEnd>_total)))
                    throw new InvalidDataException("invalid rate or loop points");
                int start=ToFrame(position,_rate);
                if(start>=_total||(_loop&&start>=_loopEnd))start=_loop?_loopStart:_total;
                if(start<_total)
                {
                    Seek(start);_current=Read(out _l,out _r);_next=Read(out _nextL,out _nextR);
                }
            }
            catch(Exception error){ResourceCleanup.Dispose(this,error);throw;}
        }
        private static int ToFrame(double time,int rate)=>!double.IsFinite(time)||time<0
            ?throw new InvalidDataException("invalid audio time"):(int)Math.Min(int.MaxValue,time*rate);
        private void Seek(int frame)
        {
            if(_vorbis!=0&&AudioNative.s2_vorbis_seek(_vorbis,(uint)frame)==0)throw AudioNative.Error("Vorbis seek");
            _mp3?.Seek(frame);
            _cursor=frame;_decodeCount=_decodeCursor=0;
        }
        private bool Read(out float l,out float r)
        {
            if(_generator is {} generated)return generated.ReadFrame(out l,out r);
            l=r=0;
            if(_loop&&_cursor>=_loopEnd)Seek(_loopStart);
            if(_cursor>=_total)return false;
            if(_vorbis!=0||_mp3 is not null)
            {
                var buffer=_decoded!;
                if(_decodeCursor>=_decodeCount)
                {
                    fixed(float* p=buffer)_decodeCount=_mp3 is {} mp3?mp3.Read(p,512):AudioNative.s2_vorbis_read(_vorbis,p,_channels,512);
                    _decodeCursor=0;
                    if(_decodeCount<=0)throw new InvalidDataException("unexpected compressed audio end");
                }
                int i=_decodeCursor++*_channels;
                l=buffer[i];r=_channels==1?l:buffer[i+1];
            }
            else
            {
                int i=2*_channels*_cursor;
                l=BinaryPrimitives.ReadInt16LittleEndian(_raw.AsSpan(i,2))/32768f;
                r=_channels==1?l:BinaryPrimitives.ReadInt16LittleEndian(_raw.AsSpan(i+2,2))/32768f;
            }
            _cursor++;return true;
        }
        public bool Frame(out float l,out float r)
        {
            if(!_current){l=r=0;return false;}
            float position=(float)(_phase/Rate);
            l=_l+position*((_next?_nextL:_l)-_l);
            r=_r+position*((_next?_nextR:_r)-_r);
            // With pitch 1 the phase numerator is an integer; a 44.1 kHz stream ends on the
            // exact output frame instead of accumulating fractional-step error.
            _phase+=_rate*(double)Pitch;
            while(_phase>=Rate&&_current)
            {
                _phase-=Rate;
                _current=_next;_l=_nextL;_r=_nextR;
                _next=_current&&Read(out _nextL,out _nextR);
            }
            return true;
        }
        public void Dispose(){if(_vorbis!=0)AudioNative.s2_vorbis_close(_vorbis);_mp3?.Dispose();_generator?.Dispose();}
    }
}
#endif
