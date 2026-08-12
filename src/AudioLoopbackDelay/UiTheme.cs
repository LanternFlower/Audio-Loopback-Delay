namespace AudioLoopbackDelay;

internal static class UiTheme
{
    public static readonly Color Background = Color.FromArgb(14, 18, 27);
    public static readonly Color Panel = Color.FromArgb(24, 30, 43);
    public static readonly Color PanelRaised = Color.FromArgb(31, 39, 55);
    public static readonly Color Border = Color.FromArgb(53, 64, 83);
    public static readonly Color Text = Color.FromArgb(238, 243, 249);
    public static readonly Color Muted = Color.FromArgb(151, 165, 184);
    public static readonly Color Accent = Color.FromArgb(45, 202, 151);
    public static readonly Color AccentBlue = Color.FromArgb(74, 144, 245);
    public static readonly Color Warning = Color.FromArgb(244, 184, 72);
    public static readonly Color Danger = Color.FromArgb(244, 101, 108);

    public static Font Font(float size, FontStyle style = FontStyle.Regular) =>
        new("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
}
