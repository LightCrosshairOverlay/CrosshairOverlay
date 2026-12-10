using System.Drawing;

namespace CrosshairOverlay;

/// <summary>
/// The settings window. Small, movable, normal window.
/// Every change is applied immediately, saved to settings.json and redrawn on the overlay.
/// Closing the window only hides it; the app keeps running in the tray.
/// Dark theme (v1.3), shape picker with icons (v1.4), minimalist layout (v1.5),
/// four languages (v1.6), rounded interface like the mockup (v1.7): pill-shaped
/// shape buttons, blue sliders, round color swatches, white Close button.
/// Colors are picked with the built-in ColorPickerForm (v1.9.1, live preview),
/// never with the Windows ColorDialog (no preview while calibrating).
/// </summary>
public sealed class SettingsForm : Form
{
    // Dark theme colors (mockup v1.7: no orange anymore, blue sliders, white Close).
    private static readonly Color DarkBackground = Color.FromArgb(32, 32, 32);
    private static readonly Color DarkControl = Color.FromArgb(45, 45, 45);
    private static readonly Color DarkButton = Color.FromArgb(58, 58, 58);
    private static readonly Color PillBackground = Color.FromArgb(51, 51, 51);
    private static readonly Color PillSelected = Color.FromArgb(74, 74, 74);
    private static readonly Color LightText = Color.FromArgb(232, 232, 232);
    private static readonly Color GreyText = Color.FromArgb(160, 160, 160);
    private static readonly Color SectionText = Color.FromArgb(138, 138, 138);
    private static readonly Color SwatchBorder = Color.FromArgb(85, 85, 85);

    // All shapes, in palette order (7 per row). v1.9.7: 28 shapes.
    private static readonly CrosshairShape[] ShapeOrder =
    {
        CrosshairShape.Dot, CrosshairShape.Plus, CrosshairShape.Cross,
        CrosshairShape.Circle, CrosshairShape.CircleDot, CrosshairShape.CirclePlus,
        CrosshairShape.Square, CrosshairShape.Diamond, CrosshairShape.Triangle,
        CrosshairShape.Tee, CrosshairShape.PlusDot, CrosshairShape.PlusGap,
        CrosshairShape.LineH, CrosshairShape.LineV, CrosshairShape.PlusGapDot,
        CrosshairShape.Corners, CrosshairShape.Chevron, CrosshairShape.DoubleRing,
        CrosshairShape.CrossDot, CrosshairShape.TeeInverted, CrosshairShape.DiamondDot,
        CrosshairShape.CirclePlusDot, CrosshairShape.SquareDot, CrosshairShape.SquarePlus,
        CrosshairShape.CircleCross, CrosshairShape.TriangleInverted, CrosshairShape.DiamondPlus,
        CrosshairShape.DoubleRingDot
    };

    private readonly AppSettings _settings;
    private bool _syncing;

    private readonly PictureBox _preview = new() { Size = new Size(110, 110), BorderStyle = BorderStyle.FixedSingle };
    private readonly Label _shapeNameLabel = new() { AutoSize = true, Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = LightText };
    private readonly Label _shapeInfoLabel = new() { AutoSize = false, Size = new Size(274, 36), Font = new Font("Segoe UI", 9f), ForeColor = GreyText };
    private readonly CheckBox _visibleBox = new() { AutoSize = true, ForeColor = LightText };
    private readonly Dictionary<CrosshairShape, RoundedButton> _shapeButtons = new();
    private readonly ToolTip _tips = new();
    private readonly Label _tailleMotLabel = new() { AutoSize = true };
    // v1.9.9: size range 4..4000 (was 4..2000).
    private readonly ColorSlider _sizeBar = new() { Minimum = 4, Maximum = 4000, Width = 280, Height = 28 };
    // v1.9.9: the value is an editable field (like the X/Y position
    // fields), so the user can type an exact number instead of dragging.
    private readonly TextBox _sizeValue = new() { Width = 48, BorderStyle = BorderStyle.None, BackColor = DarkControl, ForeColor = Color.White, TextAlign = HorizontalAlignment.Center };
    private readonly Label _epaisseurMotLabel = new() { AutoSize = true };
    private readonly ColorSlider _thicknessBar = new() { Minimum = 1, Maximum = 10, Width = 280, Height = 28 };
    private readonly TextBox _thicknessValue = new() { Width = 48, BorderStyle = BorderStyle.None, BackColor = DarkControl, ForeColor = Color.White, TextAlign = HorizontalAlignment.Center };
    private readonly List<RoundedButton> _colorButtons = new();
    // Kept as a field (v1.9.5) so Dispose can free its "+" icon bitmap.
    private readonly RoundedButton _plusButton;
    private readonly CheckBox _outlineBox = new() { AutoSize = true, ForeColor = LightText };
    // v1.9: outline color + saved custom palette. The custom swatches are
    // rebuilt only when the saved list changes (see RefreshCustomColors):
    // rebuilding them on every slider tick flickered and stole clicks.
    private readonly List<RoundedButton> _customColorButtons = new();
    private string _customColorsKey = "";
    private int _customColorsRowY;
    private readonly Label _customColorsLabel;
    private readonly Label _customEmptyLabel = new() { AutoSize = true, Font = new Font("Segoe UI", 9f), ForeColor = GreyText };
    private readonly Label _outlineColorLabel = new() { AutoSize = true, Font = new Font("Segoe UI", 9f), ForeColor = LightText };
    private readonly RoundedButton _outlineColorSwatch = new() { Size = new Size(28, 28), CornerRadius = 14 };
    private readonly Label _outlineColorHexLabel = new() { AutoSize = true, Font = new Font("Segoe UI", 9f), ForeColor = GreyText };
    private readonly TextBox _posX = new() { Width = 90, BorderStyle = BorderStyle.None, BackColor = DarkControl, ForeColor = Color.White };
    private readonly TextBox _posY = new() { Width = 90, BorderStyle = BorderStyle.None, BackColor = DarkControl, ForeColor = Color.White };
    // The X/Y letters: fixed-size labels, text vertically centered, so they
    // share the exact baseline of the numbers in the fields (a Label drawn
    // from its top and a TextBox that centers its text never lined up).
    private readonly Label _xLabel = new() { Text = "X", AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _yLabel = new() { Text = "Y", AutoSize = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly CheckBox _moveModeBox = new() { AutoSize = true, ForeColor = LightText };
    private readonly Dictionary<string, RoundedButton> _languageButtons = new();

    // Section labels and buttons whose text changes with the language.
    private readonly Label _formeLabel;
    private readonly Label _reglagesLabel;
    private readonly Label _couleurLabel;
    private readonly Label _positionLabel;
    private readonly Label _langueLabel;
    private readonly RoundedButton _centerButton;
    private readonly RoundedButton _resetButton;
    private readonly RoundedButton _closeButton;

    /// <summary>Raised after any setting value changed (already written into _settings).</summary>
    public event Action? Changed;

    /// <summary>Raised when the user toggles "Déplacer à la souris".</summary>
    public event Action<bool>? MoveModeChanged;

    public SettingsForm(AppSettings settings)
    {
        _settings = settings;
        Text = "Crosshair Overlay";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        // v1.9.4: launched over a fullscreen game, the settings window
        // opened behind the game and the app looked invisible (the
        // v1.9.3 overlay suppression hid the crosshair too). TopMost
        // keeps the window above the game — and above the overlay, so
        // the crosshair can no longer draw on top of the panel.
        TopMost = true;
        BackColor = DarkBackground;
        ForeColor = LightText;
        // The height is set at the end of the constructor from the last
        // control, so no dead space is left under the buttons (bug v1.0).
        KeyPreview = true;

        // Header row: preview on the left, current shape on the right.
        _preview.Location = new Point(12, 16);
        Controls.Add(_preview);
        _shapeNameLabel.Location = new Point(134, 20);
        Controls.Add(_shapeNameLabel);
        // The summary, on one line when it fits (like the mockup), on two
        // lines when it does not, so it is never cut off. The label is tall
        // enough for two lines (36 px); the checkbox sits below it.
        _shapeInfoLabel.Location = new Point(134, 48);
        Controls.Add(_shapeInfoLabel);
        _visibleBox.Location = new Point(134, 88);
        Controls.Add(_visibleBox);

        var y = 138;

        // Shape picker: pill-shaped buttons with a drawn icon. Only the
        // selected one gets a lighter tile and a white border.
        _formeLabel = SectionLabel(y);
        Controls.Add(_formeLabel);
        y += 18;
        for (int i = 0; i < ShapeOrder.Length; i++)
        {
            var shape = ShapeOrder[i];
            var button = new RoundedButton
            {
                Size = new Size(52, 40),
                Location = new Point(12 + (i % 7) * 57, y + (i / 7) * 46),
                CornerRadius = 12,
                BackColor = PillBackground,
                Image = CrosshairRenderer.RenderShapeIcon(shape, 52, 40),
                ImageAlign = ContentAlignment.MiddleCenter,
                Tag = shape
            };
            button.Click += (_, _) => { _settings.Shape = shape; OnChanged(); };
            _shapeButtons[shape] = button;
            Controls.Add(button);
        }
        // Rows of 7, 46 px apart, 40 px tall: the offset below the grid
        // follows the shape count (v1.9.5: 22 shapes = 4 rows), it was
        // hard-coded for 2 rows before.
        y += ((ShapeOrder.Length + 6) / 7 - 1) * 46 + 40 + 16;

        // Sliders, grouped under RÉGLAGES like the mockup, with a label on
        // the left of each one and the value on the right.
        _reglagesLabel = SectionLabel(y);
        Controls.Add(_reglagesLabel);
        y += 18;
        _tailleMotLabel.Location = new Point(12, y + 4);
        Controls.Add(_tailleMotLabel);
        _sizeBar.Location = new Point(80, y);
        _sizeValue.Location = new Point(366, y + 1);
        _sizeValue.Size = new Size(48, 26);
        Controls.Add(_sizeBar);
        Controls.Add(_sizeValue);
        y += 34;
        _epaisseurMotLabel.Location = new Point(12, y + 4);
        Controls.Add(_epaisseurMotLabel);
        _thicknessBar.Location = new Point(80, y);
        _thicknessValue.Location = new Point(366, y + 1);
        _thicknessValue.Size = new Size(48, 26);
        Controls.Add(_thicknessBar);
        Controls.Add(_thicknessValue);
        y += 28 + 16;

        // Colors: round swatches, plus a "+" circle for a custom color.
        _couleurLabel = SectionLabel(y);
        Controls.Add(_couleurLabel);
        y += 18;
        string[] presetColors = { "#FFFFFF", "#000000", "#FF0000", "#00FF00", "#FFFF00", "#00FFFF", "#FF00FF" };
        for (int i = 0; i < presetColors.Length; i++)
        {
            string html = presetColors[i];
            var button = new RoundedButton
            {
                Size = new Size(36, 36),
                Location = new Point(12 + i * 44, y),
                CornerRadius = 18,
                BackColor = ColorTranslator.FromHtml(html),
                Tag = html
            };
            button.Click += (_, _) => { _settings.ColorHtml = html; OnChanged(); };
            // The hex is the tooltip, so the user always knows which color a swatch is.
            _tips.SetToolTip(button, html);
            _colorButtons.Add(button);
            Controls.Add(button);
        }
        _plusButton = new RoundedButton
        {
            Size = new Size(36, 36),
            Location = new Point(12 + presetColors.Length * 44, y),
            CornerRadius = 18,
            BackColor = PillBackground,
            ForeColor = Color.White,
            // The "+" is drawn as two bars, not as text: a text "+" is
            // centered on its line box, which sits ~2 px above the visual
            // center of the glyph, so it always looked off-center.
            Image = RenderPlusIcon(16, 3, Color.White)
        };
        _tips.SetToolTip(_plusButton, Strings.Get(_settings.Language, "Personnalisee"));
        _plusButton.Click += (_, _) =>
        {
            // v1.9.1: the built-in picker, not the Windows ColorDialog.
            // The Windows dialog shows no preview while calibrating; this
            // one applies every change live (settings preview + overlay,
            // and its own preview box). OK keeps the color and saves it
            // in the custom palette (unless it is already a preset);
            // Cancel restores the color from before the picker opened.
            using var picker = new ColorPickerForm(_settings, isOutline: false, color =>
            {
                _settings.ColorHtml = AppSettings.NormalizeHtml(ColorTranslator.ToHtml(color)) ?? "#00FF00";
                OnChanged();
            });
            if (picker.ShowDialog(this) == DialogResult.OK)
            {
                _settings.AddCustomColor(_settings.ColorHtml);
                OnChanged();
            }
        };
        Controls.Add(_plusButton);
        y += 36 + 8;

        // v1.9: saved custom colors. One row of swatches under the presets:
        // click applies it live (preview + overlay), right-click removes it,
        // the tooltip shows its hex code. Built in RefreshCustomColors.
        _customColorsLabel = SectionLabel(y);
        Controls.Add(_customColorsLabel);
        y += 18;
        _customColorsRowY = y;
        _customEmptyLabel.Location = new Point(12, y + 5);
        Controls.Add(_customEmptyLabel);
        y += 28 + 10;

        _outlineBox.Location = new Point(12, y);
        Controls.Add(_outlineBox);
        y += 23 + 6;
        // v1.9: the outline color itself is customizable. Swatch at a fixed
        // x (the label length varies by language) + its hex code next to it,
        // so the user always knows which outline color is set.
        _outlineColorLabel.Location = new Point(32, y + 5);
        Controls.Add(_outlineColorLabel);
        _outlineColorSwatch.Location = new Point(200, y);
        _outlineColorSwatch.Click += (_, _) =>
        {
            // v1.9.1: same live picker as the main color (see above).
            using var picker = new ColorPickerForm(_settings, isOutline: true, color =>
            {
                _settings.OutlineColorHtml = AppSettings.NormalizeHtml(ColorTranslator.ToHtml(color)) ?? "#141414";
                OnChanged();
            });
            if (picker.ShowDialog(this) == DialogResult.OK)
            {
                OnChanged();
            }
        };
        Controls.Add(_outlineColorSwatch);
        _outlineColorHexLabel.Location = new Point(236, y + 5);
        Controls.Add(_outlineColorHexLabel);
        y += 28 + 16;

        // Position: rounded fields (no spin buttons, like the mockup).
        _positionLabel = SectionLabel(y);
        Controls.Add(_positionLabel);
        y += 18;
        Controls.Add(_xLabel);
        // A single-line TextBox sizes its own height to the font (~23 px);
        // it is centered in the 26 px row. Its rounded corners are applied
        // in Shown, once the height has settled: applying the region earlier
        // used the 26 px asked height, so the bottom corners came out square.
        _posX.Location = new Point(30, y + 1);
        _posX.Size = new Size(90, 26);
        Controls.Add(_posX);
        Controls.Add(_yLabel);
        _posY.Location = new Point(150, y + 1);
        _posY.Size = new Size(90, 26);
        Controls.Add(_posY);
        _centerButton = new RoundedButton
        {
            Location = new Point(280, y),
            Size = new Size(116, 26),
            CornerRadius = 8,
            BackColor = DarkButton,
            ForeColor = Color.White
        };
        _centerButton.Click += (_, _) =>
        {
            _settings.CenterOn(PrimaryScreenBounds());
            OnChanged();
        };
        Controls.Add(_centerButton);
        y += 26 + 10;
        _moveModeBox.Location = new Point(12, y);
        Controls.Add(_moveModeBox);
        y += 23 + 12;

        // Language picker: one pill per language, named in itself.
        _langueLabel = SectionLabel(y);
        Controls.Add(_langueLabel);
        y += 18;
        foreach (var (code, index) in Strings.All.Select((code, index) => (code, index)))
        {
            var button = new RoundedButton
            {
                Text = Strings.LanguageName(code),
                Size = new Size(78, 26),
                Location = new Point(12 + index * 86, y),
                CornerRadius = 13,
                BackColor = DarkBackground,
                ForeColor = Color.White,
                Tag = code
            };
            button.Click += (_, _) =>
            {
                _settings.Language = code;
                ApplyLanguage();
                OnChanged();
            };
            _languageButtons[code] = button;
            Controls.Add(button);
        }
        y += 26 + 15;

        _resetButton = new RoundedButton
        {
            Location = new Point(12, y),
            Size = new Size(110, 30),
            CornerRadius = 8,
            BackColor = DarkButton,
            ForeColor = Color.White
        };
        _resetButton.Click += (_, _) =>
        {
            var fresh = new AppSettings();
            fresh.CenterOn(PrimaryScreenBounds());
            _settings.Shape = fresh.Shape;
            _settings.Size = fresh.Size;
            _settings.Thickness = fresh.Thickness;
            _settings.ColorHtml = fresh.ColorHtml;
            _settings.DarkOutline = fresh.DarkOutline;
            _settings.OutlineColorHtml = fresh.OutlineColorHtml;
            // The saved custom palette is a user library, not a setting:
            // Reset keeps it (only the applied color goes back to green).
            _settings.X = fresh.X;
            _settings.Y = fresh.Y;
            _settings.Visible = fresh.Visible;
            OnChanged();
        };
        Controls.Add(_resetButton);
        _closeButton = new RoundedButton
        {
            Location = new Point(286, y),
            Size = new Size(110, 30),
            CornerRadius = 8,
            BackColor = Color.White,
            ForeColor = Color.FromArgb(30, 30, 30)
        };
        _closeButton.Click += (_, _) => Hide();
        Controls.Add(_closeButton);

        _visibleBox.CheckedChanged += (_, _) => { _settings.Visible = _visibleBox.Checked; OnChanged(); };
        _sizeBar.ValueChanged += (_, _) => { _settings.Size = _sizeBar.Value; OnChanged(); };
        _thicknessBar.ValueChanged += (_, _) => { _settings.Thickness = _thicknessBar.Value; OnChanged(); };
        // v1.9.9: type an exact number (4..4000 for the size, 1..10 for
        // the thickness). Same pattern as the X/Y fields: committed live,
        // keystroke by keystroke, clamped to the range.
        _sizeValue.TextChanged += (_, _) =>
        {
            if (int.TryParse(_sizeValue.Text, out int v))
            {
                _settings.Size = Math.Clamp(v, 4, 4000);
                OnChanged();
            }
        };
        _thicknessValue.TextChanged += (_, _) =>
        {
            if (int.TryParse(_thicknessValue.Text, out int v))
            {
                _settings.Thickness = Math.Clamp(v, 1, 10);
                OnChanged();
            }
        };
        // While the user is typing a number, a half-typed or empty value
        // must not be reverted by the refresh; it is re-synced on leave.
        _sizeValue.Leave += (_, _) => { _sizeValue.Text = _settings.Size.ToString(); };
        _thicknessValue.Leave += (_, _) => { _thicknessValue.Text = _settings.Thickness.ToString(); };
        // Clicking into a value field selects its whole number, so typing
        // replaces it instead of appending a digit.
        _sizeValue.Enter += (_, _) => _sizeValue.SelectAll();
        _thicknessValue.Enter += (_, _) => _thicknessValue.SelectAll();
        _sizeValue.KeyDown += (_, e) => StepNumber(e, () => _settings.Size, v => { _settings.Size = Math.Clamp(v, 4, 4000); }, upIncreases: true);
        _thicknessValue.KeyDown += (_, e) => StepNumber(e, () => _settings.Thickness, v => { _settings.Thickness = Math.Clamp(v, 1, 10); }, upIncreases: true);
        _outlineBox.CheckedChanged += (_, _) => { _settings.DarkOutline = _outlineBox.Checked; OnChanged(); };
        _posX.TextChanged += (_, _) =>
        {
            if (int.TryParse(_posX.Text, out int v))
            {
                _settings.X = v;
                OnChanged();
            }
        };
        _posY.TextChanged += (_, _) =>
        {
            if (int.TryParse(_posY.Text, out int v))
            {
                _settings.Y = v;
                OnChanged();
            }
        };
        // While the user is typing a number, a half-typed or empty value
        // must not be reverted by the refresh; it is re-synced on leave.
        _posX.Leave += (_, _) => { _posX.Text = _settings.X.ToString(); };
        _posY.Leave += (_, _) => { _posY.Text = _settings.Y.ToString(); };
        // Clicking into a position field selects its whole number, so typing
        // replaces it instead of appending a digit (960 -> 9605 sent the
        // crosshair off-screen). The value is committed live, keystroke by
        // keystroke, and clamped to the screen by AppSettings.Clamped.
        _posX.Enter += (_, _) => _posX.SelectAll();
        _posY.Enter += (_, _) => _posY.SelectAll();
        _posX.KeyDown += (_, e) => StepNumber(e, () => _settings.X, v => { _settings.X = v; }, upIncreases: false);
        _posY.KeyDown += (_, e) => StepNumber(e, () => _settings.Y, v => { _settings.Y = v; }, upIncreases: false);
        _moveModeBox.CheckedChanged += (_, _) =>
        {
            if (_syncing)
            {
                return;
            }
            MoveModeChanged?.Invoke(_moveModeBox.Checked);
        };

        KeyDown += (_, e) =>
        {
            // A slider or a position box already uses the arrows for itself.
            // Moving the crosshair as well applied the key twice (bug v1.0).
            if (ActiveControl is ColorSlider or TextBox)
            {
                return;
            }
            int step = e.Shift ? 10 : 1;
            switch (e.KeyCode)
            {
                case Keys.Left: _settings.X -= step; OnChanged(); e.Handled = true; e.SuppressKeyPress = true; break;
                case Keys.Right: _settings.X += step; OnChanged(); e.Handled = true; e.SuppressKeyPress = true; break;
                case Keys.Up: _settings.Y -= step; OnChanged(); e.Handled = true; e.SuppressKeyPress = true; break;
                case Keys.Down: _settings.Y += step; OnChanged(); e.Handled = true; e.SuppressKeyPress = true; break;
            }
        };

        FormClosing += (_, e) =>
        {
            // Never dispose: the tray icon reopens this same window.
            e.Cancel = true;
            Hide();
        };

        // No dead space under the buttons: the window ends 12 px below them.
        ClientSize = new Size(420, _closeButton.Bottom + 12);

        ApplyLanguage();
        RefreshFromSettings();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // v1.9.5: these three were never freed explicitly (the audit
            // found no leak while running — previews free the old image
            // on every refresh — but the tooltip, the preview image and
            // the "+" icon bitmap leaked one handle each at exit).
            _tips.Dispose();
            _preview.Image?.Dispose();
            _plusButton.Image?.Dispose();
            // The shape icons too (22 RenderShapeIcon bitmaps). Disposing
            // a bitmap twice is a no-op, so this is safe even if the
            // buttons free their own image first.
            foreach (var button in _shapeButtons.Values)
            {
                button.Image?.Dispose();
            }
        }
        base.Dispose(disposing);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        NativeMethods.TryEnableDarkTitleBar(Handle);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // The X/Y fields have their final height now: round their corners,
        // and line up the X/Y letters with them (same top and height, text
        // vertically centered, so the letters share the numbers' baseline).
        UiHelpers.ApplyRoundedRegion(_posX, 8);
        UiHelpers.ApplyRoundedRegion(_posY, 8);
        UiHelpers.ApplyRoundedRegion(_sizeValue, 8);
        UiHelpers.ApplyRoundedRegion(_thicknessValue, 8);
        _xLabel.Size = new Size(16, _posX.Height);
        _xLabel.Location = new Point(12, _posX.Top);
        _yLabel.Size = new Size(16, _posY.Height);
        _yLabel.Location = new Point(132, _posY.Top);
    }

    /// <summary>Renders a "+" icon of two centered bars (perfectly centered, unlike a text "+").</summary>
    private static Bitmap RenderPlusIcon(int size, int thickness, Color color)
    {
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(color);
        int c = size / 2;
        g.FillRectangle(brush, 0, c - thickness / 2, size, thickness);
        g.FillRectangle(brush, c - thickness / 2, 0, thickness, size);
        return bitmap;
    }

    /// <summary>Small grey caps label that starts a section (minimalist layout).</summary>
    private static Label SectionLabel(int y)
    {
        return new Label
        {
            Location = new Point(12, y),
            AutoSize = true,
            Font = new Font("Segoe UI", 8f),
            ForeColor = SectionText
        };
    }

    /// <summary>Bounds of the primary screen (where the game usually is).</summary>
    private static Rectangle PrimaryScreenBounds()
    {
        return Screen.PrimaryScreen?.Bounds ?? SystemInformation.VirtualScreen;
    }

    /// <summary>Up/Down in a number field steps the value (Shift = 10) instead of doing nothing. For a position, Up decreases (screen coordinates); for a size or a thickness, Up increases.</summary>
    private void StepNumber(KeyEventArgs e, Func<int> get, Action<int> apply, bool upIncreases)
    {
        if (e.KeyCode is not (Keys.Up or Keys.Down))
        {
            return;
        }
        int step = e.Shift ? 10 : 1;
        var box = ActiveControl as TextBox;
        if (box is null)
        {
            return;
        }
        int direction = e.KeyCode == Keys.Up ? 1 : -1;
        if (!upIncreases)
        {
            direction = -direction;
        }
        int next = get() + direction * step;
        apply(next);
        // Show the stepped value right away (the refresh skips a focused
        // field on purpose, so it would otherwise keep the old text).
        _syncing = true;
        box.Text = next.ToString();
        box.SelectionStart = box.Text.Length;
        _syncing = false;
        OnChanged();
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    /// <summary>Sets every fixed text from the current language (section labels, buttons, checkboxes, tooltips).</summary>
    private void ApplyLanguage()
    {
        string lang = _settings.Language;
        _formeLabel.Text = Strings.Get(lang, "Forme");
        _reglagesLabel.Text = Strings.Get(lang, "ReglagesSection");
        _couleurLabel.Text = Strings.Get(lang, "Couleur");
        _positionLabel.Text = Strings.Get(lang, "Position");
        _langueLabel.Text = Strings.Get(lang, "Langue");
        _tailleMotLabel.Text = Strings.Get(lang, "TailleMot");
        _epaisseurMotLabel.Text = Strings.Get(lang, "EpaisseurMot");
        _customColorsLabel.Text = Strings.Get(lang, "CouleursPerso");
        _customEmptyLabel.Text = Strings.Get(lang, "AucuneCouleurPerso");
        _outlineColorLabel.Text = Strings.Get(lang, "CouleurContour");
        // Force the custom swatches to rebuild on the next refresh, so
        // their tooltips switch language too (the list itself is unchanged).
        _customColorsKey = "";
        _visibleBox.Text = Strings.Get(lang, "Afficher");
        // The two option checkboxes are in capitals on the mockup.
        _outlineBox.Text = Strings.Get(lang, "ContourSombre").ToUpperInvariant();
        _moveModeBox.Text = Strings.Get(lang, "DeplacerSouris").ToUpperInvariant();
        _centerButton.Text = Strings.Get(lang, "Centrer");
        _resetButton.Text = Strings.Get(lang, "Reinitialiser");
        _closeButton.Text = Strings.Get(lang, "Fermer");
        foreach (var (shape, button) in _shapeButtons)
        {
            _tips.SetToolTip(button, Strings.ShapeName(lang, shape));
        }
        foreach (var (code, button) in _languageButtons)
        {
            bool selected = code == lang;
            button.BorderWidth = selected ? 2 : 0;
            button.BorderColor = Color.White;
            button.BackColor = selected ? DarkButton : DarkBackground;
        }
    }

    /// <summary>Syncs the move-mode checkbox from the outside (hotkey) without firing the event.</summary>
    public void SetMoveMode(bool moveMode)
    {
        _syncing = true;
        _moveModeBox.Checked = moveMode;
        _syncing = false;
    }

    /// <summary>Syncs every control from the settings (after a drag, a hotkey or a reset).</summary>
    public void RefreshFromSettings()
    {
        _syncing = true;
        string lang = _settings.Language;
        _shapeNameLabel.Text = Strings.ShapeName(lang, _settings.Shape);
        // The summary: color and size, then the thickness and the outline.
        // For a dot the thickness IS the dark ring, so "Contour 6" already
        // says it: repeating "Contour sombre" after it ("Contour 6 •
        // Contour sombre") was redundant, and the line ran past the edge
        // of the window and got cut off. Without the outline a dot has no
        // ring, so the thickness is not shown at all.
        string detail;
        string outlineHex = _settings.OutlineColorHtml.ToUpperInvariant();
        if (_settings.Shape == CrosshairShape.Dot)
        {
            detail = _settings.DarkOutline
                ? $"{Strings.Get(lang, "Contour")} {_settings.Thickness} {outlineHex}"
                : "";
        }
        else
        {
            string thicknessWord = Strings.Get(lang, "EpaisseurMot");
            detail = $"{thicknessWord} {_settings.Thickness}";
            if (_settings.DarkOutline)
            {
                detail += $" • {Strings.Get(lang, "ContourSombre")} {outlineHex}";
            }
        }
        // A custom color shows its hex code in the summary, so the user
        // always knows exactly which color is applied ("Personnalisée #FF8800").
        string colorName = Strings.ColorName(lang, _settings.ColorHtml);
        string head = colorName == Strings.Get(lang, "CouleurPerso")
            ? $"{colorName} {_settings.ColorHtml.ToUpperInvariant()} • {_settings.Size} px"
            : $"{colorName} • {_settings.Size} px";
        string oneLine = detail == "" ? head : $"{head} • {detail}";
        // One line when it fits (like the mockup), two lines when it does
        // not, so nothing is ever cut off. A 4 px safety margin: the
        // measure can underestimate, and a wrapped line in a 32 px label
        // had its second line cut off.
        _shapeInfoLabel.Text = TextRenderer.MeasureText(oneLine, _shapeInfoLabel.Font).Width <= _shapeInfoLabel.Width - 4
            ? oneLine
            : detail == "" ? head : $"{head}\n{detail}";
        _visibleBox.Checked = _settings.Visible;
        foreach (var (shape, button) in _shapeButtons)
        {
            bool selected = shape == _settings.Shape;
            button.BorderWidth = selected ? 2 : 0;
            button.BorderColor = Color.White;
            button.BackColor = selected ? PillSelected : PillBackground;
        }
        _sizeBar.Value = _settings.Size;
        // Do not overwrite a field the user is typing in.
        if (!_sizeValue.Focused)
        {
            _sizeValue.Text = _settings.Size.ToString();
        }
        _thicknessBar.Value = _settings.Thickness;
        if (!_thicknessValue.Focused)
        {
            _thicknessValue.Text = _settings.Thickness.ToString();
        }
        // The thickness slider works for every shape now (for a dot it is the
        // outline width), so it is never greyed out.
        foreach (var button in _colorButtons)
        {
            bool selected = string.Equals((string?)button.Tag, _settings.ColorHtml, StringComparison.OrdinalIgnoreCase);
            // White ring when selected; a thin grey ring otherwise, so the
            // black swatch stays visible on the dark background.
            button.BorderWidth = selected ? 3 : 1;
            button.BorderColor = selected ? Color.White : SwatchBorder;
        }
        _outlineBox.Checked = _settings.DarkOutline;
        // v1.9: outline color swatch + hex, greyed out when the outline is off.
        _outlineColorSwatch.BackColor = _settings.OutlineColor;
        _outlineColorSwatch.BorderWidth = 1;
        _outlineColorSwatch.BorderColor = SwatchBorder;
        _outlineColorSwatch.Enabled = _settings.DarkOutline;
        _outlineColorHexLabel.Text = outlineHex;
        _outlineColorHexLabel.ForeColor = _settings.DarkOutline ? GreyText : Color.FromArgb(90, 90, 90);
        _outlineColorLabel.ForeColor = _settings.DarkOutline ? LightText : Color.FromArgb(90, 90, 90);
        _tips.SetToolTip(_outlineColorSwatch, outlineHex);
        RefreshCustomColors();
        // Do not overwrite a field the user is typing in.
        if (!_posX.Focused)
        {
            _posX.Text = _settings.X.ToString();
        }
        if (!_posY.Focused)
        {
            _posY.Text = _settings.Y.ToString();
        }
        RefreshPreview();
        _syncing = false;
    }

    /// <summary>
    /// Rebuilds the "Custom colors" swatch row, only when the saved list
    /// changed (same list = only the selection ring is updated). Click
    /// applies the color live (preview + overlay via OnChanged); right-click
    /// removes it from the saved palette. The tooltip shows the hex code,
    /// so the user always knows which custom colors they saved.
    /// </summary>
    private void RefreshCustomColors()
    {
        string key = string.Join(",", _settings.CustomColors);
        void SyncSelection()
        {
            foreach (var button in _customColorButtons)
            {
                bool selected = string.Equals((string?)button.Tag, _settings.ColorHtml, StringComparison.OrdinalIgnoreCase);
                button.BorderWidth = selected ? 3 : 1;
                button.BorderColor = selected ? Color.White : SwatchBorder;
            }
        }
        if (key == _customColorsKey)
        {
            SyncSelection();
            _customEmptyLabel.Visible = _customColorButtons.Count == 0;
            return;
        }
        _customColorsKey = key;
        foreach (var button in _customColorButtons)
        {
            Controls.Remove(button);
            button.Dispose();
        }
        _customColorButtons.Clear();
        for (int i = 0; i < _settings.CustomColors.Count; i++)
        {
            string html = _settings.CustomColors[i];
            var button = new RoundedButton
            {
                Size = new Size(28, 28),
                Location = new Point(12 + i * 36, _customColorsRowY),
                CornerRadius = 14,
                BackColor = ColorTranslator.FromHtml(html),
                Tag = html
            };
            _tips.SetToolTip(button,
                $"{html} — {Strings.Get(_settings.Language, "CliquerAppliquer")} • {Strings.Get(_settings.Language, "ClicDroitSupprimer")}");
            button.Click += (_, _) => { _settings.ColorHtml = html; OnChanged(); };
            button.MouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Right)
                {
                    _settings.CustomColors.RemoveAll(c => string.Equals(c, html, StringComparison.OrdinalIgnoreCase));
                    OnChanged();
                }
            };
            _customColorButtons.Add(button);
            Controls.Add(button);
        }
        _customEmptyLabel.Visible = _customColorButtons.Count == 0;
        SyncSelection();
    }

    private void RefreshPreview()
    {
        var old = _preview.Image;
        _preview.Image = CrosshairRenderer.RenderPreview(_settings, _preview.Width, _preview.Height);
        old?.Dispose();
    }

    private void OnChanged()
    {
        if (_syncing)
        {
            return;
        }
        RefreshFromSettings();
        Changed?.Invoke();
    }
}
