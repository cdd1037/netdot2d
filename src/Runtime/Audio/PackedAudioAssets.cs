#if NETDOT2D_AUDIO
using Godot;
using NetDot2D.Pack;

namespace NetDot2D.Runtime;

internal sealed unsafe partial class AudioHost
{
    // Streams and active voices own the payload. The index only allows sharing it.
    private readonly Dictionary<string,WeakReference<byte[]>> _bytes=new(StringComparer.Ordinal);
    private int _payloadCollection=GC.CollectionCount(0);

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
        ValidateAssetKey(r.Asset,ext);
        var payload=ReadPackedAudio(r.Asset);
        AudioStream stream=r.Codec switch
        {
            "pcm16"=>new AudioStreamWav(r.Asset,r.Rate,r.Channels,r.LoopBegin,r.LoopEnd){Loop=r.Loop},
            "mp3"=>new AudioStreamMP3(r.Asset){Loop=r.Loop,LoopOffset=r.LoopOffset},
            _=>new AudioStreamOggVorbis(r.Asset){Loop=r.Loop,LoopOffset=r.LoopOffset}
        };
        stream.PackedPayload=payload;
        node.Stream=stream;
    }

    private static void ValidateAssetKey(string key,string extension)
    {
        if(key.Length!=64+extension.Length||!key.EndsWith(extension,StringComparison.Ordinal))
            throw new InvalidDataException("invalid audio asset path");
        foreach(char c in key.AsSpan(0,64))
            if(!char.IsAsciiHexDigitLower(c))throw new InvalidDataException("invalid audio asset path");
    }

    private byte[] ReadPackedAudio(string key)
    {
        // This path runs on the scene thread, separately from the audio worker.
        int collection=GC.CollectionCount(0);
        if(collection!=_payloadCollection)
        {
            _payloadCollection=collection;
            foreach(var (asset,weak) in _bytes)
                if(!weak.TryGetTarget(out _))_bytes.Remove(asset);
        }
        if(_bytes.TryGetValue(key,out var entry)&&entry.TryGetTarget(out var bytes))return bytes;
        bytes=_files.ReadAllBytes("audio/"+key);
        if(entry is null)_bytes.Add(key,new(bytes));
        else entry.SetTarget(bytes);
        return bytes;
    }

    private byte[] AudioBytes(AudioStream stream)
    {
        if(stream.PlaybackPayload is {} bytes)return bytes;
        // A script may construct a stream for a valid packed key instead of using Bind.
        string extension=stream switch
        {
            AudioStreamWav=>".pcm16",
            AudioStreamOggVorbis=>".ogg",
            AudioStreamMP3=>".mp3",
            _=>throw new InvalidDataException("unknown stream type")
        };
        ValidateAssetKey(stream.Asset,extension);
        try { return stream.PackedPayload=ReadPackedAudio(stream.Asset); }
        catch(FileNotFoundException error){throw new InvalidDataException("audio resource not exported",error);}
        catch(DirectoryNotFoundException error){throw new InvalidDataException("audio resource not exported",error);}
    }
}
#endif
