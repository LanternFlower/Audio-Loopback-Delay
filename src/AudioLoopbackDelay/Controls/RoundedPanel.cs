using System.Drawing.Drawing2D;

namespace AudioLoopbackDelay.Controls;

internal sealed class RoundedPanel : Panel
{
    public int CornerRadius { get; set; } = 12;
    public Color BorderColor { get; set; } = UiTheme.Border;

    public RoundedPanel()
    {
        DoubleBuffered = true;
        BackColor = UiTheme.Panel;
        Padding = new Padding(1);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = CreatePath(ClientRectangle, CornerRadius);
        using var pen = new Pen(BorderColor);
        e.Graphics.DrawPath(pen, path);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        using var path = CreatePath(ClientRectangle, CornerRadius);
        Region = new Region(path);
    }

    private static GraphicsPath CreatePath(Rectangle rectangle, int radius)
    {
        var path = new GraphicsPath();
        if (rectangle.Width <= 1 || rectangle.Height <= 1)
        {
            return path;
        }

        var diameter = Math.Min(radius * 2, Math.Min(rectangle.Width, rectangle.Height));
        var bounds = new Rectangle(rectangle.Location, new Size(diameter, diameter));
        path.AddArc(bounds, 180, 90);
        bounds.X = rectangle.Right - diameter - 1;
        path.AddArc(bounds, 270, 90);
        bounds.Y = rectangle.Bottom - diameter - 1;
        path.AddArc(bounds, 0, 90);
        bounds.X = rectangle.Left;
        path.AddArc(bounds, 90, 90);
        path.CloseFigure();
        return path;
    }
}
