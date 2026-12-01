using System.Windows.Media;
using BPSRChatOverlay.Models;

namespace BPSRChatOverlay.Config;

public sealed class StatusMonitorSettings
{
    internal const double MinScale = 0.5;
    internal const double MaxScale = 3.0;
    internal const int SlotCount = 12;

    public bool Enabled { get; set; }
    public int Columns { get; set; } = 1;
    public int?[] Slots { get; set; } = StatusMonitorItem.Items
        .Select(item => (int?)item.Attribute).ToArray();
    public string BackgroundColor { get; set; } = "#FF000000";
    public double BackgroundOpacity { get; set; } = 0.6;
    public string LabelColor { get; set; } = "#FFC0C0C0";
    public string ValueColor { get; set; } = "#FFFFFFFF";
    public bool TextShadow { get; set; } = true;
    public bool HighlightChanges { get; set; } = true;
    public string HighlightColor { get; set; } = "#55FFFFFF";
    public int? LeftPixels { get; set; }
    public int? TopPixels { get; set; }
    public double Scale { get; set; } = 1.0;

    internal StatusMonitorSettings Clone()
    {
        var copy = (StatusMonitorSettings)MemberwiseClone();
        copy.Slots = (int?[])Slots.Clone();
        return copy;
    }

    internal void Normalize()
    {
        var defaults = new StatusMonitorSettings();
        Columns = Columns == 2 ? 2 : 1;
        var allowed = StatusMonitorItem.Items.Select(item => (int)item.Attribute).ToHashSet();
        var normalizedSlots = new int?[SlotCount];
        var source = Slots ?? defaults.Slots;
        for (int i = 0; i < Math.Min(source.Length, SlotCount); i++)
        {
            if (source[i] is int id && allowed.Remove(id))
            {
                normalizedSlots[i] = id;
            }
        }

        Slots = normalizedSlots;
        Scale = double.IsFinite(Scale) ? Math.Clamp(Scale, MinScale, MaxScale) : defaults.Scale;
        BackgroundOpacity = double.IsFinite(BackgroundOpacity)
            ? Math.Clamp(BackgroundOpacity, 0, 1) : defaults.BackgroundOpacity;
        BackgroundColor = NormalizeColor(BackgroundColor, defaults.BackgroundColor);
        LabelColor = NormalizeColor(LabelColor, defaults.LabelColor);
        ValueColor = NormalizeColor(ValueColor, defaults.ValueColor);
        HighlightColor = NormalizeColor(HighlightColor, defaults.HighlightColor);
        if (LeftPixels is null || TopPixels is null)
        {
            LeftPixels = TopPixels = null;
        }
    }

    private static string NormalizeColor(string value, string fallback)
    {
        // ContextColor can load an external color profile; settings accept only standalone colors.
        if (!string.IsNullOrWhiteSpace(value) &&
            !value.TrimStart().StartsWith("ContextColor", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                if (ColorConverter.ConvertFromString(value) is Color color)
                {
                    return color.ToString();
                }
            }
            catch (Exception ex) when (ex is FormatException or NotSupportedException or OverflowException)
            {
                // Use the default for invalid color strings.
            }
        }

        return fallback;
    }
}
