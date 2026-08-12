namespace AudioLoopbackDelay.Core;

/// <summary>
/// A deterministic, band-limited maximum-length sequence used as the ranging signal.
/// Its sharp autocorrelation peak makes it suitable for loopback delay measurement.
/// </summary>
public sealed class RangingSignal
{
    public const int Period = 65_535;

    private readonly float[] samples = new float[Period];

    public RangingSignal(int sampleRate)
    {
        if (sampleRate is < 8_000 or > 384_000)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        BuildSequence(sampleRate);
    }

    public float GetSample(long index, float linearLevel)
    {
        var wrapped = (int)(index % Period);
        if (wrapped < 0)
        {
            wrapped += Period;
        }

        return samples[wrapped] * linearLevel;
    }

    public void Fill(Span<float> destination, long startIndex, float linearLevel)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            destination[i] = GetSample(startIndex + i, linearLevel);
        }
    }

    public static float DbToLinear(double db) => (float)Math.Pow(10.0, db / 20.0);

    private void BuildSequence(int sampleRate)
    {
        var raw = new float[Period];
        uint state = 0xACE1;
        for (var i = 0; i < raw.Length; i++)
        {
            raw[i] = (state & 1) == 0 ? -1f : 1f;
            var bit = ((state >> 0) ^ (state >> 2) ^ (state >> 3) ^ (state >> 5)) & 1;
            state = (state >> 1) | (bit << 15);
        }

        // Remove very low and ultrasonic energy. This keeps the test usable on
        // ordinary audio interfaces while preserving the correlation peak.
        var lowPassAlpha = 1.0 - Math.Exp(-2.0 * Math.PI * Math.Min(14_000, sampleRate * 0.38) / sampleRate);
        var highPassPole = Math.Exp(-2.0 * Math.PI * 80.0 / sampleRate);
        double previousInput = 0;
        double highPassed = 0;
        double lowPassed = 0;
        double peak = 0;

        // Two passes allow the IIR state to settle around the periodic boundary.
        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 0; i < raw.Length; i++)
            {
                highPassed = raw[i] - previousInput + highPassPole * highPassed;
                previousInput = raw[i];
                lowPassed += lowPassAlpha * (highPassed - lowPassed);
                if (pass == 1)
                {
                    samples[i] = (float)lowPassed;
                    peak = Math.Max(peak, Math.Abs(lowPassed));
                }
            }
        }

        var normalization = peak > 0 ? 1.0 / peak : 1.0;
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (float)(samples[i] * normalization);
        }
    }
}
