using AudioLoopbackDelay.Core;

var tests = new (string Name, Action Run)[]
{
    ("整数样本延迟", IntegerDelay),
    ("亚样本延迟", FractionalDelay),
    ("反相链路", InvertedPath),
    ("无信号不锁定", SilenceDoesNotLock),
    ("统计标准差", Statistics)
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        test.Run();
        Console.WriteLine($"PASS  {test.Name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL  {test.Name}: {exception.Message}");
    }
}

Console.WriteLine($"完成：{tests.Length - failures}/{tests.Length} 通过");
return failures == 0 ? 0 : 1;

static void IntegerDelay()
{
    const int sampleRate = 48_000;
    const int delay = 731;
    var reference = CreateReference(sampleRate, 48_000);
    var captured = ApplyDelay(reference, delay);
    var result = DelayAnalyzer.Analyze(reference, captured, sampleRate, 0, 2_000);
    Assert(result.IsLocked, result.Detail);
    Assert(Math.Abs(result.DelaySamples - delay) < 0.1, $"期望 {delay}，实际 {result.DelaySamples:F3}");
}

static void FractionalDelay()
{
    const int sampleRate = 48_000;
    const double delay = 237.35;
    var reference = CreateReference(sampleRate, 48_000);
    var captured = ApplyDelay(reference, delay);
    var result = DelayAnalyzer.Analyze(reference, captured, sampleRate, 0, 2_000);
    Assert(result.IsLocked, result.Detail);
    Assert(Math.Abs(result.DelaySamples - delay) < 0.25, $"期望 {delay:F2}，实际 {result.DelaySamples:F3}");
}

static void SilenceDoesNotLock()
{
    var silence = new float[12_000];
    var result = DelayAnalyzer.Analyze(silence, silence, 48_000, 0, 1_000);
    Assert(!result.IsLocked, "静音不应锁定");
}

static void InvertedPath()
{
    const int delay = 419;
    var reference = CreateReference(48_000, 48_000);
    var captured = ApplyDelay(reference, delay);
    for (var index = 0; index < captured.Length; index++)
    {
        captured[index] = -captured[index];
    }

    var result = DelayAnalyzer.Analyze(reference, captured, 48_000, 0, 2_000);
    Assert(result.IsLocked, result.Detail);
    Assert(Math.Abs(result.DelaySamples - delay) < 0.1, $"期望 {delay}，实际 {result.DelaySamples:F3}");
    Assert(result.GainDb > -0.1, $"反相链路增益应接近 0 dB，实际 {result.GainDb:F3}");
}

static void Statistics()
{
    var result = MeasurementStatistics.StandardDeviation(new[] { 1.0, 2.0, 3.0 });
    Assert(Math.Abs(result - 1.0) < 1e-12, $"期望 1，实际 {result}");
}

static float[] CreateReference(int sampleRate, int count)
{
    var signal = new RangingSignal(sampleRate);
    var values = new float[count];
    signal.Fill(values, 0, 0.2f);
    return values;
}

static float[] ApplyDelay(float[] source, double delay)
{
    var result = new float[source.Length];
    for (var outputIndex = 0; outputIndex < result.Length; outputIndex++)
    {
        var sourcePosition = outputIndex - delay;
        var left = (int)Math.Floor(sourcePosition);
        var fraction = sourcePosition - left;
        if (left >= 0 && left + 1 < source.Length)
        {
            result[outputIndex] = (float)(source[left] * (1 - fraction) + source[left + 1] * fraction);
        }
    }

    return result;
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
