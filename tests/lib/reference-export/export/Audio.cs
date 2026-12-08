using Godot;
using NetDot2D.Pack;
using System.Security.Cryptography;

public partial class Export
{
    private static AudioBusRecord[]? ReadAudioBuses()
    {
        var buses=new AudioBusRecord[AudioServer.BusCount];
        for(int i=0;i<buses.Length;i++)
        {
            if(i>0&&AudioServer.GetBusSend(i)!="Master"||AudioServer.GetBusEffectCount(i)!=0||AudioServer.IsBusSolo(i))
                throw new InvalidDataException("audio layout supports direct-to-Master buses without solo or effects");
            float db=AudioServer.GetBusVolumeDb(i);
            if(!float.IsFinite(db))throw new InvalidDataException("non-finite audio bus gain");
            buses[i]=new(AudioServer.GetBusName(i).ToString(),db,AudioServer.IsBusMute(i));
        }
        return buses is [{Name:"Master",VolumeDb:0,Muted:false}]?null:buses;
    }
    private AudioRecord ReadAudio(AudioStreamPlayer a,string here)
    {
        var s=a.Stream;
        string bus=a.Bus.ToString();
        if(s is null)return new(null,null,0,0,false,0,0,0,a.VolumeDb,bus);
        if(s is AudioStreamPolyphonic poly)
            return new(null,null,0,0,false,0,0,0,a.VolumeDb,bus,poly.Polyphony);
        if(s is AudioStreamMP3 mp3)
        {
            if(mp3.Loop&&mp3.BeatCount!=0)throw new InvalidDataException($"{here}: MP3 beat-based loops are not supported");
            return new(AudioFile(mp3.Data,"mp3"),"mp3",0,0,mp3.Loop,0,0,mp3.LoopOffset,a.VolumeDb,bus);
        }
        if(s is AudioStreamWav wav)
        {
            if(wav.Format==AudioStreamWav.FormatEnum.Format16Bits)return Wav(wav,here,a.VolumeDb,bus);
            string path=wav.ResourcePath;
            if(path.StartsWith("res://")&&path.EndsWith(".wav",StringComparison.OrdinalIgnoreCase))
            {
                using var cfg=new ConfigFile();
                if(cfg.Load(path+".import")==Error.Ok)
                {
                    var options=new Godot.Collections.Dictionary();
                    foreach(string key in cfg.GetSectionKeys("params"))options[key]=cfg.GetValue("params",key);
                    options["compress/mode"]=0;
                    using var pcm=AudioStreamWav.LoadFromBuffer(Godot.FileAccess.GetFileAsBytes(path),options);
                    if(pcm is not null)return Wav(pcm,here,a.VolumeDb,bus);
                }
            }
        }
        if(s is AudioStreamOggVorbis ogg && ogg.ResourcePath.StartsWith("res://") &&
            ogg.ResourcePath.EndsWith(".ogg",StringComparison.OrdinalIgnoreCase))
            return new(AudioFile(Godot.FileAccess.GetFileAsBytes(ogg.ResourcePath),"ogg"),"ogg",0,0,
                       ogg.Loop,0,0,ogg.LoopOffset,a.VolumeDb,bus);
        throw new InvalidDataException($"{here}: unsupported audio stream type");
    }
    private AudioRecord Wav(AudioStreamWav wav,string here,float volume,string bus)
    {
        if(wav.Format!=AudioStreamWav.FormatEnum.Format16Bits ||
            wav.LoopMode is not (AudioStreamWav.LoopModeEnum.Disabled or AudioStreamWav.LoopModeEnum.Forward))
            throw new InvalidDataException($"{here}: only PCM16 and forward WAV loops are supported");
        return new(AudioFile(wav.Data,"pcm16"),"pcm16",wav.MixRate,wav.Stereo?2:1,
                   wav.LoopMode==AudioStreamWav.LoopModeEnum.Forward,wav.LoopBegin,wav.LoopEnd,0,volume,bus);
    }
    private string AudioFile(byte[] bytes,string ext)
    {
        if(bytes.Length==0)throw new InvalidDataException("empty audio asset");
        string name=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()+"."+ext;
        string dir=Path.Combine(_out,"audio");Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir,name),bytes);return name;
    }
}
