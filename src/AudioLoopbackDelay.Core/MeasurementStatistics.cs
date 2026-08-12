namespace AudioLoopbackDelay.Core;

public static class MeasurementStatistics
{
    public static double StandardDeviation(IEnumerable<double> values)
    {
        var samples = values.ToArray();
        if (samples.Length < 2)
        {
            return 0;
        }

        var mean = samples.Average();
        var sum = samples.Sum(value => (value - mean) * (value - mean));
        return Math.Sqrt(sum / (samples.Length - 1));
    }
}
