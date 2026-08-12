using System.Buffers.Binary;
using AudioLoopbackDelay.Core;
using NAudio.Wave;

namespace AudioLoopbackDelay.Audio;

internal sealed class SignalWaveProvider : IWaveProvider
{
    private readonly RangingSignal signal;
    private readonly SampleRingBuffer referenceBuffer;
    private readonly int outputChannel;
    private readonly float level;
    private long framePosition;

    public SignalWaveProvider(
        int sampleRate,
        int channelCount,
        int outputChannel,
        double signalLevelDbFs,
        SampleRingBuffer referenceBuffer)
    {
        if (outputChannel < 0 || outputChannel >= channelCount)
        {
            throw new ArgumentOutOfRangeException(nameof(outputChannel));
        }

        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, channelCount);
        this.outputChannel = outputChannel;
        this.referenceBuffer = referenceBuffer;
        signal = new RangingSignal(sampleRate);
        level = RangingSignal.DbToLinear(signalLevelDbFs);
    }

    public WaveFormat WaveFormat { get; }

    public int Read(byte[] buffer, int offset, int count)
    {
        var frameCount = count / WaveFormat.BlockAlign;
        var mono = new float[frameCount];
        signal.Fill(mono, framePosition, level);
        var target = buffer.AsSpan(offset, frameCount * WaveFormat.BlockAlign);
        target.Clear();

        for (var frame = 0; frame < frameCount; frame++)
        {
            var sampleOffset = ((frame * WaveFormat.Channels) + outputChannel) * sizeof(float);
            BinaryPrimitives.WriteSingleLittleEndian(target.Slice(sampleOffset, sizeof(float)), mono[frame]);
        }

        referenceBuffer.Write(mono);
        framePosition += frameCount;
        return frameCount * WaveFormat.BlockAlign;
    }
}
