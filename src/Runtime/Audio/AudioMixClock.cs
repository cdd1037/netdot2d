using System.Diagnostics;

namespace NetDot2D.Runtime;

internal sealed class AudioMixClock(double queueBudget, double deviceBufferTime)
{
    private long _mixTime;
    public double OutputLatency { get; } = queueBudget + deviceBufferTime;

    public void Submitted(long timestamp, double queueTime)
    {
        // Publish one virtual mix timestamp for the block just submitted. For callers using
        // mixedPosition + timeSinceMix - outputLatency, the fixed budget cancels out,
        // leaving the queue depth measured at that mix plus the estimated device latency.
        long correction = (long)Math.Round((queueBudget - queueTime) * Stopwatch.Frequency);
        Volatile.Write(ref _mixTime, timestamp - correction);
    }

    public double GetTimeSinceLastMix(long timestamp)
    {
        long mixTime = Volatile.Read(ref _mixTime);
        // After the buffered samples have drained, don't extrapolate through a mixer stall.
        return mixTime == 0 ? 0 : Math.Clamp(Stopwatch.GetElapsedTime(mixTime, timestamp).TotalSeconds, 0, queueBudget);
    }
}
