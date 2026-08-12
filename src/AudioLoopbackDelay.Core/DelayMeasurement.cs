namespace AudioLoopbackDelay.Core;

public sealed record DelayMeasurement(
    DateTimeOffset Timestamp,
    int SampleRate,
    double DelaySamples,
    double Correlation,
    double SignalLevelDbFs,
    double SignalToNoiseDb,
    double GainDb,
    bool IsLocked,
    string Detail)
{
    public double DelayMilliseconds => DelaySamples * 1000.0 / SampleRate;
}
