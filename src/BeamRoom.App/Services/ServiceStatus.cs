using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace BeamRoom.Services;

public enum StatusLevel
{
    Ok,
    Busy,
    Warning,
    Error,
    Off,
}

/// <summary>A service state shown as a colored chip on the TV and in Settings.</summary>
public sealed record ServiceStatus(string Text, StatusLevel Level);

public static class StatusColors
{
    public static Color Dot(StatusLevel level) => level switch
    {
        StatusLevel.Ok => ColorHelper.FromArgb(255, 0x3D, 0xD6, 0x8C),
        StatusLevel.Busy => ColorHelper.FromArgb(255, 0x4F, 0x8C, 0xFF),
        StatusLevel.Warning => ColorHelper.FromArgb(255, 0xF5, 0xB5, 0x44),
        StatusLevel.Error => ColorHelper.FromArgb(255, 0xFF, 0x6B, 0x6B),
        _ => ColorHelper.FromArgb(255, 0x5A, 0x62, 0x73),
    };

    public static Color Text(StatusLevel level) => level switch
    {
        StatusLevel.Ok => ColorHelper.FromArgb(255, 0x7F, 0xE3, 0xB1),
        StatusLevel.Busy => ColorHelper.FromArgb(255, 0xA9, 0xC6, 0xFF),
        StatusLevel.Warning => ColorHelper.FromArgb(255, 0xF5, 0xC9, 0x78),
        StatusLevel.Error => ColorHelper.FromArgb(255, 0xFF, 0x9A, 0x9A),
        _ => ColorHelper.FromArgb(255, 0x8A, 0x93, 0xA6),
    };

    public static SolidColorBrush DotBrush(StatusLevel level) => new(Dot(level));

    public static SolidColorBrush TextBrush(StatusLevel level) => new(Text(level));

    public static SolidColorBrush Brush(byte r, byte g, byte b) => new(ColorHelper.FromArgb(255, r, g, b));
}
