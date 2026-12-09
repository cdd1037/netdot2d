using System.Diagnostics;
using Godot;
using NetDot2D.Runtime;

internal static partial class UnitChecks
{
    private static void AudioTiming()
    {
        const double device = .012, budget = .040;
        var clock = new AudioMixClock(budget, device);
        long Now(double seconds) => (long)Math.Round(seconds * Stopwatch.Frequency);
        double Audible(double mixed, double now, double cachedDelay) =>
            mixed + clock.GetTimeSinceLastMix(Now(now)) - cachedDelay;
        void NearTime(double actual, double expected) =>
            Check(Math.Abs(actual - expected) < .000001, $"audio timing: {actual:F6} expected {expected:F6}");

        using var scene = new SceneTree(_ => null)
        {
            AudioHostFactory = () => throw new InvalidOperationException("A clock query must not open an audio device")
        };
        NearTime(AudioServer.GetOutputLatency(), 0);
        NearTime(AudioServer.GetTimeSinceLastMix(), 0);
        scene.InitializedAudioHost = new TimingHost(clock, Now(1));

        double latency = AudioServer.GetOutputLatency(); // Cache before the first submission.
        NearTime(latency, budget + device);
        NearTime(AudioServer.GetTimeSinceLastMix(), 0);
        clock.Submitted(Now(1), .010);   // Cold start: only one mixed block is queued.
        NearTime(AudioServer.GetTimeSinceLastMix(), .030);
        NearTime(Audible(.010, 1, latency), -device);
        clock.Submitted(Now(1), .040);   // Immediate prefill doesn't move the audible head.
        NearTime(Audible(.040, 1, latency), -device);
        NearTime(Audible(.040, 1.015, latency), .015 - device);
        clock.Submitted(Now(1.017), .033); // Queue consumes 17 ms, mixer adds 10 ms.
        NearTime(AudioServer.GetOutputLatency(), latency);
        NearTime(Audible(.050, 1.017, latency), .017 - device);
        NearTime(Audible(.050, 1.085, latency), .050 - device); // Device underrun: stop extrapolating.
        clock.Submitted(Now(1.090), .010);
        NearTime(Audible(.060, 1.090, latency), .050 - device); // Refill starts at the last submitted position.
        Console.WriteLine("PASS read-only audio timing and cached latency across prefill, refill, drain and restart");
    }

    private sealed class TimingHost(AudioMixClock clock, long timestamp) : IAudioHost
    {
        public double GetTimeSinceLastMix() => clock.GetTimeSinceLastMix(timestamp);
        public double GetOutputLatency() => clock.OutputLatency;
        public void Play(AudioStreamPlayer node, AudioStream stream, float position, int generation) => throw new NotSupportedException();
        public void Stop(AudioStreamPlayer node) => throw new NotSupportedException();
    }
}
