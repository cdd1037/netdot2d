using System.Diagnostics;

namespace Godot;

public static class Time
{
    private static readonly long Start=Stopwatch.GetTimestamp();
    public static ulong GetTicksMsec()=>(ulong)Stopwatch.GetElapsedTime(Start).Ticks/TimeSpan.TicksPerMillisecond;
    public static ulong GetTicksUsec()=>(ulong)Stopwatch.GetElapsedTime(Start).Ticks/10;
}
