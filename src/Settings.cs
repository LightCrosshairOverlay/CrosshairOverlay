using System.Drawing;
using System.Text.Json;

namespace CrosshairOverlay;

/// <summary>
/// Crosshair shapes offered by the app.
/// WARNING: the order is part of the saved format (settings.json stores the
/// numeric value). Never reorder, only append at the end.
/// </summary>
public enum CrosshairShape
{
    Dot,
    Plus,
    Cross,
    Circle,
    CircleDot,
    CirclePlus,
    Square,
    Diamond,
    Triangle,
    Tee,
    PlusDot,
    PlusGap,
    LineH,
    LineV,
    // v1.9.5: 8 new shapes, appended at the end (never reorder — the
    // numeric value is what settings.json stores).
    PlusGapDot,
    Corners,
    Chevron,
    DoubleRing,
    CrossDot,
    TeeInverted,
    DiamondDot,
    CirclePlusDot,
    // v1.9.7: 6 more shapes, appended at the end (never reorder — the
    // numeric value is what settings.json stores).
    SquareDot,
    SquarePlus,
    CircleCross,
    TriangleInverted,
    DiamondPlus,
    DoubleRingDot
}

/// <summary>
    /// User settings, saved as JSON in %LOCALAPPDATA%\CrosshairOverlay\settings.json.
    /// This file is the only file the app ever writes.
    /// </summary>
public sealed class AppSettings
{
    public CrosshairShape Shape { get; set; } = CrosshairShape.Plus;
    public int Size { get; set; } = 24;
    public int Thickness { get; set; } = 3;
    public string ColorHtml { get; set; } = "#00FF00";
    public bool DarkOutline { get; set; } = true;
    /// <summary>Color of the dark outline (v1.9, customizable). Default = the old hard-coded #141414.</summary>
    public string OutlineColorHtml { get; set; } = "#141414";
    /// <summary>
    /// Custom colors the user saved with the "+" picker (v1.9). Most recent first,
    /// max 8, stored as "#RRGGBB". Shown in the "Custom colors" row; clicking one
    /// applies it live, right-clicking one removes it.
    /// </summary>
    public List<string> CustomColors { get; set; } = new();
    public int X { get; set; } = -1;
    public int Y { get; set; } = -1;
    public bool Visible { get; set; } = true;

    /// <summary>Interface language code: "fr", "en", "ru" or "es". Default French.</summary>
    public string Language { get; set; } = "fr";

    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CrosshairOverlay", "settings.json");

    public Color Color
    {
        get
        {
            try { return ColorTranslator.FromHtml(ColorHtml); }
            catch { return Color.Lime; }
        }
    }

    public Color OutlineColor
    {
        get
        {
            try { return ColorTranslator.FromHtml(OutlineColorHtml); }
            catch { return Color.FromArgb(255, 20, 20, 20); }
        }
    }

    /// <summary>Normalizes "#rrggbb" / named colors to upper-case "#RRGGBB", or null if invalid.</summary>
    public static string? NormalizeHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }
        try
        {
            var c = ColorTranslator.FromHtml(html.Trim());
            // Always "#RRGGBB": ToHtml returns a name ("Red") for named
            // colors, and the palette / tooltips must show a hex code.
            return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Adds a color to the saved custom palette (most recent first, max 8).
    /// Preset colors are not saved: they already have a swatch. Returns true if added.
    /// </summary>
    public bool AddCustomColor(string html)
    {
        var normalized = NormalizeHtml(html);
        if (normalized is null)
        {
            return false;
        }
        string[] presets = { "#FFFFFF", "#000000", "#FF0000", "#00FF00", "#FFFF00", "#00FFFF", "#FF00FF" };
        if (presets.Contains(normalized))
        {
            return false;
        }
        CustomColors.RemoveAll(c => string.Equals(NormalizeHtml(c), normalized, StringComparison.OrdinalIgnoreCase));
        CustomColors.Insert(0, normalized);
        while (CustomColors.Count > 8)
        {
            CustomColors.RemoveAt(CustomColors.Count - 1);
        }
        return true;
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
                if (loaded is not null)
                {
                    return loaded.Clamped();
                }
            }
        }
        catch
        {
            // A corrupt settings file must never stop the app from starting.
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Saving is best effort; the overlay keeps working without it.
        }
    }

    /// <summary>Center of the given screen, used when no position was saved yet.</summary>
    public void CenterOn(Rectangle screen)
    {
        X = screen.Left + screen.Width / 2;
        Y = screen.Top + screen.Height / 2;
    }

    /// <summary>Keep every value inside its valid range.</summary>
    public AppSettings Clamped()
    {
        // v1.9.9: size range 4..4000 (was 4..2000, then 4..80).
        Size = Math.Clamp(Size, 4, 4000);
        Thickness = Math.Clamp(Thickness, 1, 10);
        if (!Enum.IsDefined(Shape))
        {
            Shape = CrosshairShape.Plus;
        }
        if (Language is not ("fr" or "en" or "ru" or "es"))
        {
            Language = "fr";
        }
        // Outline color: fall back to the old hard-coded dark grey on bad input.
        OutlineColorHtml = NormalizeHtml(OutlineColorHtml) ?? "#141414";
        ColorHtml = NormalizeHtml(ColorHtml) ?? "#00FF00";
        // Custom palette: keep only valid, deduplicated "#RRGGBB" values, max 8.
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cleaned = new List<string>();
        foreach (var c in CustomColors ?? new List<string>())
        {
            var normalized = NormalizeHtml(c);
            if (normalized is not null && seen.Add(normalized))
            {
                cleaned.Add(normalized);
            }
            if (cleaned.Count >= 8)
            {
                break;
            }
        }
        CustomColors = cleaned;
        // The position: -1 means "not set yet, center on the screen".
        // Any real value must stay on the screen, otherwise a typed number
        // (or an appended digit) sends the crosshair off-screen and it vanishes.
        var screen = SystemInformation.VirtualScreen;
        if (X != -1)
        {
            X = Math.Clamp(X, screen.Left, screen.Right - 1);
        }
        if (Y != -1)
        {
            Y = Math.Clamp(Y, screen.Top, screen.Bottom - 1);
        }
        return this;
    }
}
