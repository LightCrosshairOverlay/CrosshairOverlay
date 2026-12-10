using System.Drawing;
using System.Drawing.Drawing2D;

namespace CrosshairOverlay;

/// <summary>
/// A color picker built into the app (v1.9.1), replacing the Windows
/// ColorDialog. The Windows dialog is modal and gives no live feedback:
/// while it is open the user cannot see what the color does to the
/// crosshair. This picker applies every change live, in two places at
/// once: the settings window's preview + the overlay itself (through
/// the onPick callback), and its own preview box, so the result is
/// visible while calibrating. The picker's own preview updates on every
/// mouse move; the overlay + settings are throttled to one apply per
/// 40 ms (v1.9.2), otherwise the full-screen redraw per pixel lagged
/// the slide. OK keeps the color, Cancel (or the X) restores the color
/// from before the picker opened.
/// </summary>
public sealed class ColorPickerForm : Form
{
    private static readonly Color DarkBackground = Color.FromArgb(32, 32, 32);
    private static readonly Color DarkControl = Color.FromArgb(45, 45, 45);
    private static readonly Color DarkButton = Color.FromArgb(58, 58, 58);
    private static readonly Color LightText = Color.FromArgb(232, 232, 232);
    private static readonly Color GreyText = Color.FromArgb(160, 160, 160);

    private readonly AppSettings _previewSettings;
    private readonly bool _isOutline;
    private readonly Action<Color> _onPick;
    private readonly Color _initial;

    private double _hue; // 0-360
    private double _sat; // 0-1
    private double _val; // 0-1
    private Color _current;
    private bool _syncing;
    private bool _confirmed;
    private bool _draggingSv;
    private bool _draggingHue;

    private readonly PictureBox _svBox = new() { Size = new Size(200, 200), BorderStyle = BorderStyle.FixedSingle };
    private readonly PictureBox _hueBox = new() { Size = new Size(200, 20), BorderStyle = BorderStyle.FixedSingle };
    private readonly PictureBox _previewBox = new() { Size = new Size(110, 110), BorderStyle = BorderStyle.FixedSingle };
    private readonly Label _hexLiveLabel = new() { AutoSize = true, Font = new Font("Segoe UI", 9f), ForeColor = GreyText };
    private readonly NumericUpDown _redBox = new() { Minimum = 0, Maximum = 255, Width = 56, BackColor = DarkControl, ForeColor = Color.White };
    private readonly NumericUpDown _greenBox = new() { Minimum = 0, Maximum = 255, Width = 56, BackColor = DarkControl, ForeColor = Color.White };
    private readonly NumericUpDown _blueBox = new() { Minimum = 0, Maximum = 255, Width = 56, BackColor = DarkControl, ForeColor = Color.White };
    private readonly TextBox _hexBox = new() { Width = 100, MaxLength = 7, BackColor = DarkControl, ForeColor = Color.White };
    private Bitmap? _svBitmap;

    // v1.9.2: throttling the live apply. Every mouse-move on the palette
    // used to redraw the full-screen overlay at once (a ~8 Mo bitmap +
    // UpdateLayeredWindow per pixel), so the UI thread fell behind the
    // mouse and the slide lagged. The picker's own preview still updates
    // on every move (cheap, 110x110); the overlay + settings only get
    // the latest color every 40 ms (~25 fps), and the exact final color
    // is flushed on mouse-up / OK.
    private readonly System.Windows.Forms.Timer _liveTimer = new() { Interval = 40 };
    private Color? _pendingLive;
    private Color _appliedLive;

    /// <param name="settings">Current settings (only read: shape/size/thickness for the preview).</param>
    /// <param name="isOutline">True to pick the outline color, false to pick the crosshair color.</param>
    /// <param name="onPick">Called with every candidate color, live, so the caller can apply it.</param>
    public ColorPickerForm(AppSettings settings, bool isOutline, Action<Color> onPick)
    {
        _isOutline = isOutline;
        _onPick = onPick;
        _initial = isOutline ? settings.OutlineColor : settings.Color;
        _current = _initial;
        _appliedLive = _initial;
        _liveTimer.Tick += (_, _) => FlushLive();

        // A copy for the picker's own preview. For the outline the preview
        // forces the outline on: if it is off in the settings, the picked
        // color would be invisible in the preview, which defeats the point.
        _previewSettings = new AppSettings
        {
            Shape = settings.Shape,
            Size = settings.Size,
            Thickness = settings.Thickness,
            ColorHtml = settings.ColorHtml,
            DarkOutline = isOutline || settings.DarkOutline,
            OutlineColorHtml = settings.OutlineColorHtml,
            Language = settings.Language
        };

        string lang = settings.Language;
        Text = isOutline ? Strings.Get(lang, "CouleurContour") : Strings.Get(lang, "ChoisirCouleur");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        // v1.9.4: same as the settings window — the picker must stay
        // above the topmost overlay, or the crosshair would draw on
        // top of it while calibrating.
        TopMost = true;
        BackColor = DarkBackground;
        ForeColor = LightText;
        ShowInTaskbar = false;

        _svBox.Location = new Point(12, 12);
        Controls.Add(_svBox);
        _previewBox.Location = new Point(224, 12);
        Controls.Add(_previewBox);
        _hexLiveLabel.Location = new Point(224, 128);
        Controls.Add(_hexLiveLabel);

        _hueBox.Location = new Point(12, 224);
        Controls.Add(_hueBox);
        var hueLabel = new Label
        {
            Text = Strings.Get(lang, "Teinte"),
            Location = new Point(224, 226),
            AutoSize = true,
            Font = new Font("Segoe UI", 9f),
            ForeColor = LightText
        };
        Controls.Add(hueLabel);

        // R / G / B numbers, then the hex field, on two rows.
        int y = 258;
        AddRgbRow("R", _redBox, 12, y);
        AddRgbRow("G", _greenBox, 100, y);
        AddRgbRow("B", _blueBox, 188, y);
        y += 34;
        var hexLabel = new Label
        {
            Text = "Hex",
            Location = new Point(12, y + 3),
            AutoSize = true,
            Font = new Font("Segoe UI", 9f),
            ForeColor = LightText
        };
        Controls.Add(hexLabel);
        _hexBox.Location = new Point(48, y);
        Controls.Add(_hexBox);
        // The hex of the color being picked, next to the field, so a typed
        // value and the live value are never confused.
        var hexHint = new Label
        {
            Text = Strings.Get(lang, "HexExemple"),
            Location = new Point(156, y + 3),
            AutoSize = true,
            Font = new Font("Segoe UI", 9f),
            ForeColor = GreyText
        };
        Controls.Add(hexHint);

        var okButton = new RoundedButton
        {
            Text = "OK",
            Location = new Point(132, y + 38),
            Size = new Size(100, 30),
            CornerRadius = 8,
            BackColor = Color.White,
            ForeColor = Color.FromArgb(30, 30, 30)
        };
        okButton.Click += (_, _) => { _confirmed = true; FlushLive(); DialogResult = DialogResult.OK; Close(); };
        Controls.Add(okButton);
        var cancelButton = new RoundedButton
        {
            Text = Strings.Get(lang, "Annuler"),
            Location = new Point(240, y + 38),
            Size = new Size(100, 30),
            CornerRadius = 8,
            BackColor = DarkButton,
            ForeColor = Color.White
        };
        cancelButton.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(cancelButton);
        // Enter = OK (keep), Esc = Cancel (restore the original color).
        AcceptButton = okButton;
        CancelButton = cancelButton;

        ClientSize = new Size(352, y + 38 + 30 + 12);

        _svBox.Paint += (_, e) => DrawSvMarker(e.Graphics);
        _hueBox.Paint += (_, e) => DrawHueMarker(e.Graphics);
        _svBox.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { _draggingSv = true; _svBox.Capture = true; PickSv(e.X, e.Y); } };
        _svBox.MouseMove += (_, e) => { if (_draggingSv) { PickSv(e.X, e.Y); } };
        _svBox.MouseUp += (_, _) => { _draggingSv = false; _svBox.Capture = false; FlushLive(); };
        _hueBox.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { _draggingHue = true; _hueBox.Capture = true; PickHue(e.X); } };
        _hueBox.MouseMove += (_, e) => { if (_draggingHue) { PickHue(e.X); } };
        _hueBox.MouseUp += (_, _) => { _draggingHue = false; _hueBox.Capture = false; FlushLive(); };
        _redBox.ValueChanged += (_, _) => PickRgb();
        _greenBox.ValueChanged += (_, _) => PickRgb();
        _blueBox.ValueChanged += (_, _) => PickRgb();
        _hexBox.TextChanged += (_, _) => PickHex();

        FormClosing += (_, _) =>
        {
            _liveTimer.Stop();
            _pendingLive = null;
            // Cancel (or the X): put the original color back, live, so
            // nothing the user tried while calibrating sticks.
            if (!_confirmed)
            {
                _onPick(_initial);
            }
        };

        _hueBox.Image = RenderHueBitmap(_hueBox.Width, _hueBox.Height);
        ToHsv(_initial, out _hue, out _sat, out _val);
        RenderSvBitmap();
        SetColor(_initial, applyLive: false);
    }

    private void AddRgbRow(string letter, NumericUpDown box, int x, int y)
    {
        var label = new Label
        {
            Text = letter,
            Location = new Point(x, y + 3),
            AutoSize = true,
            Font = new Font("Segoe UI", 9f),
            ForeColor = LightText
        };
        Controls.Add(label);
        box.Location = new Point(x + 16, y);
        Controls.Add(box);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _svBitmap?.Dispose();
            _liveTimer.Dispose();
            _hueBox.Image?.Dispose();
            _previewBox.Image?.Dispose();
        }
        base.Dispose(disposing);
    }

    private void PickSv(int x, int y)
    {
        double s = Math.Clamp((double)x / Math.Max(1, _svBox.Width), 0, 1);
        double v = Math.Clamp(1 - (double)y / Math.Max(1, _svBox.Height), 0, 1);
        SetColor(FromHsv(_hue, s, v), applyLive: true);
    }

    private void PickHue(int x)
    {
        double h = Math.Clamp((double)x / Math.Max(1, _hueBox.Width), 0, 1) * 360;
        // A new hue means a new saturation/value square.
        if (Math.Abs(h - _hue) >= 0.5)
        {
            _hue = h;
            RenderSvBitmap();
        }
        SetColor(FromHsv(_hue, _sat, _val), applyLive: true);
    }

    private void PickRgb()
    {
        if (_syncing)
        {
            return;
        }
        SetColor(Color.FromArgb((int)_redBox.Value, (int)_greenBox.Value, (int)_blueBox.Value), applyLive: true);
    }

    private void PickHex()
    {
        if (_syncing)
        {
            return;
        }
        string text = _hexBox.Text.Trim();
        if (text.Length is not (6 or 7))
        {
            return;
        }
        var normalized = AppSettings.NormalizeHtml(text);
        if (normalized is null)
        {
            return;
        }
        SetColor(ColorTranslator.FromHtml(normalized), applyLive: true);
    }

    /// <summary>Applies a candidate color: syncs every control, redraws the picker's preview, and (live) the caller.</summary>
    private void SetColor(Color color, bool applyLive)
    {
        _current = color;
        ToHsv(color, out _hue, out _sat, out _val);
        _syncing = true;
        _redBox.Value = color.R;
        _greenBox.Value = color.G;
        _blueBox.Value = color.B;
        string hex = AppSettings.NormalizeHtml(ColorTranslator.ToHtml(color)) ?? "#000000";
        _hexBox.Text = hex;
        _hexLiveLabel.Text = hex;
        _syncing = false;
        _svBox.Invalidate();
        _hueBox.Invalidate();
        RefreshPreview();
        if (applyLive)
        {
            QueueLive(color);
        }
    }

    /// <summary>Queues a live color for the overlay: at most one apply per 40 ms, always the latest.</summary>
    private void QueueLive(Color color)
    {
        _pendingLive = color;
        if (!_liveTimer.Enabled)
        {
            _liveTimer.Start();
        }
    }

    /// <summary>Applies the latest queued color now (timer tick, mouse-up, OK).</summary>
    private void FlushLive()
    {
        _liveTimer.Stop();
        if (_pendingLive is Color pending && pending != _appliedLive)
        {
            _appliedLive = pending;
            _onPick(pending);
        }
        _pendingLive = null;
    }

    private void RefreshPreview()
    {
        string hex = AppSettings.NormalizeHtml(ColorTranslator.ToHtml(_current)) ?? "#000000";
        if (_isOutline)
        {
            _previewSettings.OutlineColorHtml = hex;
        }
        else
        {
            _previewSettings.ColorHtml = hex;
        }
        var old = _previewBox.Image;
        _previewBox.Image = CrosshairRenderer.RenderPreview(_previewSettings, _previewBox.Width, _previewBox.Height);
        old?.Dispose();
    }

    private void RenderSvBitmap()
    {
        var old = _svBitmap;
        var bitmap = new Bitmap(_svBox.Width, _svBox.Height);
        using (var g = Graphics.FromImage(bitmap))
        {
            // Solid hue, then white (low saturation, left) and black
            // (low value, bottom) gradients over it: the standard HSV square.
            g.Clear(FromHsv(_hue, 1, 1));
            var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            using var white = new LinearGradientBrush(rect, Color.FromArgb(255, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Horizontal);
            g.FillRectangle(white, rect);
            using var black = new LinearGradientBrush(rect, Color.FromArgb(0, 0, 0, 0), Color.FromArgb(255, 0, 0, 0), LinearGradientMode.Vertical);
            g.FillRectangle(black, rect);
        }
        _svBitmap = bitmap;
        _svBox.Image = bitmap;
        old?.Dispose();
    }

    private static Bitmap RenderHueBitmap(int width, int height)
    {
        var bitmap = new Bitmap(width, height);
        using var g = Graphics.FromImage(bitmap);
        for (int x = 0; x < width; x++)
        {
            using var brush = new SolidBrush(FromHsv((double)x / Math.Max(1, width) * 360, 1, 1));
            g.FillRectangle(brush, x, 0, 1, height);
        }
        return bitmap;
    }

    private void DrawSvMarker(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int x = (int)Math.Round(_sat * _svBox.Width);
        int y = (int)Math.Round((1 - _val) * _svBox.Height);
        using var white = new Pen(Color.White, 2);
        using var black = new Pen(Color.Black, 1);
        g.DrawEllipse(white, x - 7, y - 7, 14, 14);
        g.DrawEllipse(black, x - 9, y - 9, 18, 18);
    }

    private void DrawHueMarker(Graphics g)
    {
        int x = (int)Math.Round(_hue / 360 * _hueBox.Width);
        using var white = new Pen(Color.White, 2);
        using var black = new Pen(Color.Black, 1);
        g.DrawLine(white, x, 0, x, _hueBox.Height);
        g.DrawLine(black, x - 2, 0, x - 2, _hueBox.Height);
        g.DrawLine(black, x + 2, 0, x + 2, _hueBox.Height);
    }

    private static void ToHsv(Color c, out double h, out double s, out double v)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double d = max - min;
        v = max;
        s = max == 0 ? 0 : d / max;
        if (d == 0)
        {
            h = 0;
        }
        else if (max == r)
        {
            h = 60 * (((g - b) / d) % 6);
        }
        else if (max == g)
        {
            h = 60 * (((b - r) / d) + 2);
        }
        else
        {
            h = 60 * (((r - g) / d) + 4);
        }
        if (h < 0)
        {
            h += 360;
        }
    }

    private static Color FromHsv(double h, double s, double v)
    {
        double c = v * s;
        double x = c * (1 - Math.Abs(((h / 60) % 2) - 1));
        double m = v - c;
        double r, g, b;
        if (h < 60) { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else { r = c; g = 0; b = x; }
        return Color.FromArgb(
            (int)Math.Round((r + m) * 255),
            (int)Math.Round((g + m) * 255),
            (int)Math.Round((b + m) * 255));
    }
}
