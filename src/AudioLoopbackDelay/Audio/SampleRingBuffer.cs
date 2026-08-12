namespace AudioLoopbackDelay.Audio;

internal sealed class SampleRingBuffer
{
    private readonly object sync = new();
    private readonly float[] samples;
    private long totalWritten;

    public SampleRingBuffer(int capacity)
    {
        samples = new float[capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity))];
    }

    public long TotalWritten
    {
        get
        {
            lock (sync)
            {
                return totalWritten;
            }
        }
    }

    public int Capacity => samples.Length;

    public void Write(ReadOnlySpan<float> source)
    {
        lock (sync)
        {
            foreach (var sample in source)
            {
                samples[(int)(totalWritten % samples.Length)] = sample;
                totalWritten++;
            }
        }
    }

    public bool TryRead(long startIndex, Span<float> destination)
    {
        lock (sync)
        {
            if (startIndex < Math.Max(0, totalWritten - samples.Length) ||
                startIndex + destination.Length > totalWritten)
            {
                return false;
            }

            for (var i = 0; i < destination.Length; i++)
            {
                destination[i] = samples[(int)((startIndex + i) % samples.Length)];
            }

            return true;
        }
    }
}
