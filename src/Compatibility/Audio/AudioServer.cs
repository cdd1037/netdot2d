namespace Godot;

/// <summary>Project buses routed directly to Master. The mixer reads control changes at block boundaries.</summary>
public static class AudioServer
{
    public enum PlaybackType { Default,Stream,Sample }
    private sealed class Bus(string name,float db=0,bool muted=false)
    {
        public readonly string Name=name;
        public float Db=db;
        public float Gain=AudioStreamPlayer.DecibelsToGain(db);
        public volatile bool Muted=muted;
    }
    private static Bus[] _buses=[new("Master")];
    internal static void Configure(IEnumerable<(string Name,float Db,bool Muted)> records)
    {
        var buses=records.Select(x=>new Bus(x.Name,x.Db,x.Muted)).ToArray();
        if(buses.Length==0)buses=[new("Master")];
        if(buses.Length>64||buses[0].Name!="Master"||buses.Any(b=>string.IsNullOrEmpty(b.Name))||
            buses.Select(b=>b.Name).Distinct(StringComparer.Ordinal).Count()!=buses.Length)
            throw new InvalidDataException("invalid audio bus layout");
        Volatile.Write(ref _buses,buses);
    }
    public static string GetDriverName()=>SceneTree.Active?.AudioDriverName?.Invoke()??"Dummy";
    public static double GetTimeSinceLastMix()=>SceneTree.Active?.AudioHostFactory?.Invoke().GetTimeSinceLastMix()??0;
    public static double GetOutputLatency()=>SceneTree.Active?.AudioHostFactory?.Invoke().GetOutputLatency()??0;
    public static int BusCount=>Volatile.Read(ref _buses).Length;
    public static StringName GetBusName(int bus)=>Volatile.Read(ref _buses)[bus].Name;
    public static int GetBusIndex(StringName name)
    {
        var buses=Volatile.Read(ref _buses);
        return Array.FindIndex(buses,b=>b.Name==name.Value);
    }
    public static void SetBusMute(int bus,bool enable)=>Volatile.Read(ref _buses)[bus].Muted=enable;
    public static bool IsBusMute(int bus)=>Volatile.Read(ref _buses)[bus].Muted;
    public static void SetBusVolumeDb(int bus,float volumeDb)
    {
        var b=Volatile.Read(ref _buses)[bus];
        var gain=AudioStreamPlayer.DecibelsToGain(volumeDb);
        Volatile.Write(ref b.Db,volumeDb);Volatile.Write(ref b.Gain,gain);
    }
    public static float GetBusVolumeDb(int bus)=>Volatile.Read(ref Volatile.Read(ref _buses)[bus].Db);
    internal static float GetGain(string name)
    {
        var buses=Volatile.Read(ref _buses);
        var master=buses[0];
        if(master.Muted)return 0;
        float gain=Volatile.Read(ref master.Gain);
        for(int i=1;i<buses.Length;i++)
            if(buses[i].Name==name)return buses[i].Muted?0:gain*Volatile.Read(ref buses[i].Gain);
        return gain;
    }
}
