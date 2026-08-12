using AudioLoopbackDelay.Core;

namespace AudioLoopbackDelay.Audio;

internal abstract class MeasurementSessionBase : IAudioMeasurementSession
{
    private readonly MeasurementSettings settings;
    private readonly System.Threading.Timer analysisTimer;
    private int analysisInProgress;
    private bool disposed;

    protected MeasurementSessionBase(MeasurementSettings settings)
    {
        this.settings = settings;
        var capacity = settings.SampleRate * 5;
        ReferenceBuffer = new SampleRingBuffer(capacity);
        CaptureBuffer = new SampleRingBuffer(capacity);
        analysisTimer = new System.Threading.Timer(Analyze, null, Timeout.Infinite, Timeout.Infinite);
    }

    public event EventHandler<DelayMeasurement>? MeasurementAvailable;
    public event EventHandler<Exception>? Failed;

    public abstract string BackendDescription { get; }

    protected SampleRingBuffer ReferenceBuffer { get; }
    protected SampleRingBuffer CaptureBuffer { get; }
    protected double TimelineOffsetSamples { get; set; }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        StartAudio();
        analysisTimer.Change(900, 500);
    }

    public void Stop()
    {
        analysisTimer.Change(Timeout.Infinite, Timeout.Infinite);
        StopAudio();
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        analysisTimer.Dispose();
        try
        {
            StopAudio();
        }
        finally
        {
            DisposeAudio();
        }
    }

    protected abstract void StartAudio();
    protected abstract void StopAudio();
    protected abstract void DisposeAudio();

    protected void ReportFailure(Exception exception) => Failed?.Invoke(this, exception);

    private void Analyze(object? state)
    {
        if (Interlocked.Exchange(ref analysisInProgress, 1) != 0)
        {
            return;
        }

        try
        {
            var commonEnd = Math.Min(ReferenceBuffer.TotalWritten, CaptureBuffer.TotalWritten);
            var maximumShift = (int)Math.Ceiling(settings.SampleRate * settings.MaximumDelayMilliseconds / 1000.0);
            var startPadding = settings.SampleRate / 10;
            var wanted = Math.Min(ReferenceBuffer.Capacity, maximumShift + (settings.SampleRate * 2));
            if (commonEnd < Math.Min(wanted, settings.SampleRate / 2))
            {
                return;
            }

            var count = (int)Math.Min(commonEnd, wanted);
            var start = commonEnd - count;
            var reference = new float[count];
            var captured = new float[count];
            if (!ReferenceBuffer.TryRead(start, reference) || !CaptureBuffer.TryRead(start, captured))
            {
                return;
            }

            var result = DelayAnalyzer.Analyze(
                reference,
                captured,
                settings.SampleRate,
                -startPadding,
                maximumShift + startPadding,
                TimelineOffsetSamples);
            MeasurementAvailable?.Invoke(this, result);
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }
        finally
        {
            Interlocked.Exchange(ref analysisInProgress, 0);
        }
    }
}
