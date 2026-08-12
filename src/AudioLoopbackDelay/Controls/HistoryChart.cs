using System.Drawing.Drawing2D;
using AudioLoopbackDelay.Core;

namespace AudioLoopbackDelay.Controls;

internal sealed class HistoryChart : Control
{
    private readonly List<DelayMeasurement> measurements = [];

    public HistoryChart()
    {
        DoubleBuffered = true;
        BackColor = UiTheme.Panel;
        ForeColor = UiTheme.Text;
        Font = UiTheme.Font(9);
    }

    public void AddMeasurement(DelayMeasurement measurement)
    {
        if (!measurement.IsLocked)
        {
            return;
        }

        measurements.Add(measurement);
        if (measurements.Count > 120)
        {
            measurements.RemoveAt(0);
        }

        Invalidate();
    }

    public void ClearMeasurements()
    {
        measurements.Clear();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var chart = new Rectangle(52, 20, Math.Max(1, Width - 70), Math.Max(1, Height - 48));
        using var gridPen = new Pen(UiTheme.Border, 1) { DashStyle = DashStyle.Dot };

        if (measurements.Count == 0)
        {
            using var brush = new SolidBrush(UiTheme.Muted);
            const string message = "开始测量后，这里将显示延迟稳定性曲线";
            var size = e.Graphics.MeasureString(message, Font);
            e.Graphics.DrawString(message, Font, brush, (Width - size.Width) / 2, (Height - size.Height) / 2);
            return;
        }

        var values = measurements.Select(value => value.DelayMilliseconds).ToArray();
        var min = values.Min();
        var max = values.Max();
        var rangePadding = Math.Max(0.05, (max - min) * 0.3);
        min -= rangePadding;
        max += rangePadding;

        using var labelBrush = new SolidBrush(UiTheme.Muted);
        for (var line = 0; line <= 4; line++)
        {
            var y = chart.Top + (chart.Height * line / 4f);
            e.Graphics.DrawLine(gridPen, chart.Left, y, chart.Right, y);
            var value = max - ((max - min) * line / 4.0);
            e.Graphics.DrawString($"{value:F2}", Font, labelBrush, 4, y - 8);
        }

        if (measurements.Count == 1)
        {
            using var dot = new SolidBrush(UiTheme.Accent);
            e.Graphics.FillEllipse(dot, chart.Left - 3, chart.Top + (chart.Height / 2) - 3, 6, 6);
            return;
        }

        var points = new PointF[measurements.Count];
        for (var index = 0; index < measurements.Count; index++)
        {
            var x = chart.Left + chart.Width * index / (float)(measurements.Count - 1);
            var normalized = (measurements[index].DelayMilliseconds - min) / (max - min);
            var y = chart.Bottom - (float)(normalized * chart.Height);
            points[index] = new PointF(x, y);
        }

        using var glow = new Pen(Color.FromArgb(55, UiTheme.Accent), 7);
        using var linePen = new Pen(UiTheme.Accent, 2.2f);
        e.Graphics.DrawLines(glow, points);
        e.Graphics.DrawLines(linePen, points);
    }
}
