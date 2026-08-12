namespace AudioLoopbackDelay.Core;

public static class DelayAnalyzer
{
    private const int SparsePoints = 384;
    private const int DensePoints = 8_192;

    /// <summary>
    /// Finds the signed offset where captured[c] best matches reference[r], with offset c-r.
    /// timelineOffsetSamples is the difference between the reference and capture stream origins.
    /// </summary>
    public static DelayMeasurement Analyze(
        ReadOnlySpan<float> reference,
        ReadOnlySpan<float> captured,
        int sampleRate,
        int minimumShift,
        int maximumShift,
        double timelineOffsetSamples = 0)
    {
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        if (reference.Length < 2_048 || captured.Length < 2_048)
        {
            return NoLock(sampleRate, "正在积累测量数据…");
        }

        var validMinimum = Math.Max(minimumShift, -reference.Length + 1_024);
        var validMaximum = Math.Min(maximumShift, captured.Length - 1_024);
        if (validMinimum > validMaximum)
        {
            return NoLock(sampleRate, "可用于相关计算的数据不足");
        }

        var bestShift = validMinimum;
        var bestScore = double.NegativeInfinity;
        for (var shift = validMinimum; shift <= validMaximum; shift++)
        {
            var score = Math.Abs(Correlation(reference, captured, shift, SparsePoints));
            if (score > bestScore)
            {
                bestScore = score;
                bestShift = shift;
            }
        }

        var left = bestShift > validMinimum
            ? Math.Abs(Correlation(reference, captured, bestShift - 1, DensePoints))
            : bestScore;
        var center = Math.Abs(Correlation(reference, captured, bestShift, DensePoints));
        var right = bestShift < validMaximum
            ? Math.Abs(Correlation(reference, captured, bestShift + 1, DensePoints))
            : bestScore;

        var denominator = left - (2 * center) + right;
        var fractional = Math.Abs(denominator) > 1e-12
            ? 0.5 * (left - right) / denominator
            : 0.0;
        fractional = Math.Clamp(fractional, -0.5, 0.5);

        var (gain, residualRms, signalRms) = Fit(reference, captured, bestShift, DensePoints);
        var capturedRms = RootMeanSquare(captured);
        var signalLevelDb = LinearToDb(capturedRms);
        var snr = residualRms > 1e-12
            ? 20.0 * Math.Log10(Math.Max(signalRms, 1e-12) / residualRms)
            : 120.0;
        var gainDb = LinearToDb(Math.Abs(gain));
        var measuredDelay = bestShift + fractional - timelineOffsetSamples;
        var locked = center >= 0.45 && signalLevelDb > -72 && snr >= 3 && measuredDelay >= 0;

        var detail = locked
            ? center >= 0.85 && snr >= 18 ? "信号稳定" : "已锁定，建议提高测试电平或减少噪声"
            : signalLevelDb <= -72 ? "输入信号过低，请检查环回连接"
            : measuredDelay < 0 ? "检测到无效时间偏移，请重新开始测量"
            : "相关峰不明确，请检查通道和音频增强设置";

        return new DelayMeasurement(
            DateTimeOffset.Now,
            sampleRate,
            measuredDelay,
            center,
            signalLevelDb,
            snr,
            gainDb,
            locked,
            detail);
    }

    private static DelayMeasurement NoLock(int sampleRate, string detail) =>
        new(DateTimeOffset.Now, sampleRate, 0, 0, -120, 0, -120, false, detail);

    private static double Correlation(
        ReadOnlySpan<float> reference,
        ReadOnlySpan<float> captured,
        int shift,
        int requestedPoints)
    {
        GetOverlap(reference.Length, captured.Length, shift, out var referenceStart, out var capturedStart, out var count);
        if (count < 64)
        {
            return double.NegativeInfinity;
        }

        var points = Math.Min(requestedPoints, count);
        var stride = Math.Max(1, count / points);
        double xy = 0;
        double xx = 0;
        double yy = 0;
        var used = 0;
        for (var i = 0; i < count && used < points; i += stride, used++)
        {
            var x = reference[referenceStart + i];
            var y = captured[capturedStart + i];
            xy += x * y;
            xx += x * x;
            yy += y * y;
        }

        return xx > 1e-20 && yy > 1e-20 ? xy / Math.Sqrt(xx * yy) : 0;
    }

    private static (double Gain, double ResidualRms, double SignalRms) Fit(
        ReadOnlySpan<float> reference,
        ReadOnlySpan<float> captured,
        int shift,
        int requestedPoints)
    {
        GetOverlap(reference.Length, captured.Length, shift, out var referenceStart, out var capturedStart, out var count);
        var points = Math.Min(requestedPoints, count);
        var stride = Math.Max(1, count / Math.Max(1, points));
        double xy = 0;
        double xx = 0;
        var used = 0;
        for (var i = 0; i < count && used < points; i += stride, used++)
        {
            var x = reference[referenceStart + i];
            var y = captured[capturedStart + i];
            xy += x * y;
            xx += x * x;
        }

        var gain = xx > 1e-20 ? xy / xx : 0;
        double residualPower = 0;
        double signalPower = 0;
        used = 0;
        for (var i = 0; i < count && used < points; i += stride, used++)
        {
            var predicted = gain * reference[referenceStart + i];
            var residual = captured[capturedStart + i] - predicted;
            residualPower += residual * residual;
            signalPower += predicted * predicted;
        }

        return (
            gain,
            Math.Sqrt(residualPower / Math.Max(1, used)),
            Math.Sqrt(signalPower / Math.Max(1, used)));
    }

    private static void GetOverlap(
        int referenceLength,
        int capturedLength,
        int shift,
        out int referenceStart,
        out int capturedStart,
        out int count)
    {
        referenceStart = Math.Max(0, -shift);
        capturedStart = Math.Max(0, shift);
        count = Math.Min(referenceLength - referenceStart, capturedLength - capturedStart);
    }

    private static double RootMeanSquare(ReadOnlySpan<float> values)
    {
        if (values.IsEmpty)
        {
            return 0;
        }

        double power = 0;
        var stride = Math.Max(1, values.Length / 16_384);
        var count = 0;
        for (var i = 0; i < values.Length; i += stride)
        {
            power += values[i] * values[i];
            count++;
        }

        return Math.Sqrt(power / count);
    }

    private static double LinearToDb(double linear) =>
        linear > 1e-12 ? 20.0 * Math.Log10(linear) : -120.0;
}
