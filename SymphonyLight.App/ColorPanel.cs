using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    public sealed class ColorPanel : UserControl
    {
        private readonly BleService _ble;

        private Panel _colorWheel = null!;
        private Panel _preview = null!;
        private Label _previewLabel = null!;
        private DarkSlider _brightnessSlider = null!;
        private Label _brightnessValue = null!;
        private WarmColdRing _warmCold = null!;
        private Label _warmColdValue = null!;
        private Button _powerButton = null!;
        private TextBox _hexBox = null!;
        private NumericUpDown _rBox = null!;
        private NumericUpDown _gBox = null!;
        private NumericUpDown _bBox = null!;
        private FlowLayoutPanel _customPresets = null!;
        private Button _savePresetButton = null!;
        private readonly ToolTip _tooltip = new();
        private Bitmap? _wheelBitmap;

        private readonly System.Windows.Forms.Timer _brightnessDebounce = new() { Interval = 120 };

        private bool _dragging;
        private bool _syncing;
        private DateTime _lastSend = DateTime.MinValue;
        private int _hue;
        private int _sat;
        private int _r;
        private int _g;
        private int _b;
        private int _lastCustomPresetCount = -1;

        private static readonly Color[] PresetColors =
        {
            Color.FromArgb(0, 255, 0),      // 1 green
            Color.FromArgb(255, 0, 0),      // 2 red
            Color.FromArgb(0, 255, 255),    // 3 cyan
            Color.FromArgb(255, 0, 255),    // 4 magenta
            Color.FromArgb(255, 255, 0),    // 5 yellow
            Color.FromArgb(255, 255, 255)   // 6 white
        };

        public ColorPanel(BleService ble)
        {
            _ble = ble;
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(30, 30, 36);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9.5f);

            BuildUi();
            PowerState.Changed += UpdatePowerButton;
            SyncFromState();
        }

        // ------------------------------------------------------------------ ui

        private void BuildUi()
        {
            var title = new Label
            {
                Text = "Colour",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = Color.White,
                Location = new Point(24, 16),
                Size = new Size(300, 32)
            };
            Controls.Add(title);

            var subtitle = new Label
            {
                Text = "Click or drag on the wheel to pick a hue and saturation.",
                ForeColor = Color.Gray,
                Location = new Point(26, 50),
                Size = new Size(420, 20)
            };
            Controls.Add(subtitle);

            _colorWheel = new Panel
            {
                Size = new Size(330, 330),
                Location = new Point(24, 84),
                BackColor = Color.FromArgb(30, 30, 36)
            };
            _colorWheel.Paint += Wheel_Paint;
            _colorWheel.MouseDown += Wheel_MouseDown;
            _colorWheel.MouseMove += Wheel_MouseMove;
            _colorWheel.MouseUp += (_, __) => _dragging = false;
            Controls.Add(_colorWheel);

            // ---- warm / cool ring -------------------------------------------
            Controls.Add(new Label
            {
                Text = "Warm ↔ cool ring",
                ForeColor = Color.Gray,
                Location = new Point(24, 424),
                Size = new Size(200, 18)
            });

            _warmCold = new WarmColdRing
            {
                Location = new Point(24, 446),
                Size = new Size(170, 170)
            };
            _warmCold.AngleChanged += (_, __) => ApplyWarmCold();
            Controls.Add(_warmCold);

            _warmColdValue = new Label
            {
                Location = new Point(208, 446),
                Size = new Size(150, 56),
                ForeColor = Color.Gainsboro,
                Text = ""
            };
            Controls.Add(_warmColdValue);

            Controls.Add(new Label
            {
                Text = "Drag the ring marker\r\nto go warmer\r\nor cooler.",
                ForeColor = Color.FromArgb(110, 110, 120),
                Location = new Point(208, 508),
                Size = new Size(172, 70),
                AutoSize = false
            });

            // ---- right-hand column ------------------------------------------
            int x = 390;

            var previewCaption = new Label
            {
                Text = "Current colour",
                ForeColor = Color.Gray,
                Location = new Point(x, 84),
                Size = new Size(200, 18)
            };
            Controls.Add(previewCaption);

            _preview = new Panel
            {
                Location = new Point(x, 104),
                Size = new Size(140, 74),
                BackColor = Color.Red,
                BorderStyle = BorderStyle.FixedSingle
            };
            Controls.Add(_preview);

            _previewLabel = new Label
            {
                Location = new Point(x + 152, 104),
                Size = new Size(160, 74),
                ForeColor = Color.Gainsboro,
                Text = ""
            };
            Controls.Add(_previewLabel);

            var brightnessCaption = new Label
            {
                Text = "Brightness",
                ForeColor = Color.Gray,
                Location = new Point(x, 196),
                Size = new Size(120, 18)
            };
            Controls.Add(brightnessCaption);

            _brightnessValue = new Label
            {
                Text = "500",
                ForeColor = Color.White,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(x + 220, 194),
                Size = new Size(60, 20)
            };
            Controls.Add(_brightnessValue);

            _brightnessSlider = new DarkSlider
            {
                Minimum = 3,
                Maximum = 1000,
                Location = new Point(x, 216),
                Size = new Size(300, 28)
            };
            _brightnessSlider.ValueChanged += (_, __) =>
            {
                _brightnessValue.Text = _brightnessSlider.Value.ToString();
                if (_syncing) return;
                _brightnessDebounce.Stop();
                _brightnessDebounce.Start();
            };
            Controls.Add(_brightnessSlider);

            _brightnessDebounce.Tick += (_, __) =>
            {
                _brightnessDebounce.Stop();
                int value = _brightnessSlider.Value;
                StateService.Current.Brightness = value;
                PowerState.EnsureOn(_ble);
                StateService.SaveAsync();
                _ = _ble.SendAsync(Frame.Brightness(value));
            };

            var presetCaption = new Label
            {
                Text = "Presets",
                ForeColor = Color.Gray,
                Location = new Point(x, 268),
                Size = new Size(120, 18)
            };
            Controls.Add(presetCaption);

            for (int i = 0; i < PresetColors.Length; i++)
            {
                var swatch = new Button
                {
                    Size = new Size(42, 42),
                    Location = new Point(x + i * 48, 288),
                    BackColor = PresetColors[i],
                    FlatStyle = FlatStyle.Flat,
                    Tag = i,
                    TabStop = false
                };
                swatch.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
                swatch.FlatAppearance.BorderSize = 1;
                swatch.Click += Preset_Click;
                Controls.Add(swatch);
            }

            _powerButton = new Button
            {
                Location = new Point(x, 352),
                Size = new Size(140, 40),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold)
            };
            _powerButton.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            _powerButton.Click += (_, __) =>
                PowerState.Set(_ble, !StateService.Current.PowerOn);
            Controls.Add(_powerButton);

            // ---- exact hex / RGB -------------------------------------------
            Controls.Add(new Label
            {
                Text = "Hex / RGB",
                ForeColor = Color.Gray,
                Location = new Point(x, 404),
                Size = new Size(104, 18)
            });

            _hexBox = new TextBox
            {
                Location = new Point(x, 424),
                Size = new Size(104, 26),
                BackColor = Color.FromArgb(45, 45, 52),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Text = "#FF0000",
                MaxLength = 7
            };
            _hexBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                CommitHex();
            };
            _hexBox.Leave += (_, __) => CommitHex();
            Controls.Add(_hexBox);

            _rBox = BuildRgbBox(x + 112, "R");
            _gBox = BuildRgbBox(x + 188, "G");
            _bBox = BuildRgbBox(x + 264, "B");

            _savePresetButton = new Button
            {
                Text = "+ Save preset",
                Location = new Point(x, 458),
                Size = new Size(140, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White
            };
            _savePresetButton.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            _savePresetButton.Click += (_, __) => SavePreset();
            Controls.Add(_savePresetButton);

            // ---- user-saved presets ----------------------------------------
            Controls.Add(new Label
            {
                Text = "My presets",
                ForeColor = Color.Gray,
                Location = new Point(x, 496),
                Size = new Size(160, 18)
            });

            _customPresets = new FlowLayoutPanel
            {
                Location = new Point(x, 516),
                Size = new Size(360, 68),
                BackColor = Color.FromArgb(30, 30, 36),
                AutoScroll = true,
                WrapContents = true,
                Padding = new Padding(0)
            };
            Controls.Add(_customPresets);

            Controls.Add(new Label
            {
                Text = "Wheel, hex/RGB and presets switch the\r\nlight back to static colour mode. Right-click a\r\nsaved preset to delete it.",
                ForeColor = Color.FromArgb(110, 110, 120),
                Location = new Point(x, 594),
                Size = new Size(360, 58),
                AutoSize = false
            });

            BuildWheelBitmap();
        }

        private NumericUpDown BuildRgbBox(int x, string channel)
        {
            Controls.Add(new Label
            {
                Text = channel,
                ForeColor = Color.Gray,
                Location = new Point(x, 406),
                Size = new Size(64, 18)
            });

            var box = new NumericUpDown
            {
                Location = new Point(x, 424),
                Size = new Size(64, 26),
                Minimum = 0,
                Maximum = 255,
                BackColor = Color.FromArgb(45, 45, 52),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = HorizontalAlignment.Center
            };
            box.ValueChanged += (_, __) => OnRgbBoxChanged();
            Controls.Add(box);
            return box;
        }

        private void OnRgbBoxChanged()
        {
            if (_syncing || _rBox == null || _gBox == null || _bBox == null) return;
            ApplyExactRgb((int)_rBox.Value, (int)_gBox.Value, (int)_bBox.Value, forceSend: false);
        }

        private void CommitHex()
        {
            if (_syncing) return;

            if (!ColorUtil.TryParseHex(_hexBox.Text, out int r, out int g, out int b))
            {
                // Put the box back to the actual colour after a bad entry.
                UpdatePreview();
                return;
            }

            ApplyExactRgb(r, g, b, forceSend: true);
        }

        private void ApplyExactRgb(int r, int g, int b, bool forceSend)
        {
            r = Math.Clamp(r, 0, 255);
            g = Math.Clamp(g, 0, 255);
            b = Math.Clamp(b, 0, 255);

            var (hue, sat) = ColorUtil.RgbToHsvScaled(r, g, b);
            ApplyColor(hue, sat, forceSend, (r, g, b));
        }

        /// <summary>
        /// Startup restore: runs the exact same path as typing a value into the
        /// Hex box — update the box, then CommitHex() → ApplyExactRgb() →
        /// ApplyColor() — so the UI state and the 0x04 frame match a manual pick.
        /// </summary>
        public void ApplySavedHex(string hex)
        {
            if (!ColorUtil.TryParseHex(hex, out int r, out int g, out int b)) return;

            _hexBox.Text = ColorUtil.ToHex(r, g, b);
            CommitHex();
        }

        private void SavePreset()
        {
            string hex = ColorUtil.ToHex(_r, _g, _b);

            using var dialog = new TextPromptDialog(
                "Save preset",
                "Name this colour (optional — leave blank to use the hex value).",
                hex);

            var owner = FindForm();
            if (dialog.ShowDialog(owner ?? (IWin32Window)this) != DialogResult.OK) return;

            string name = dialog.Value;
            if (string.IsNullOrWhiteSpace(name)) name = hex;

            StateService.Current.CustomPresets.Add(new SavedColor { Name = name, Hex = hex });
            StateService.SaveAsync();
            RebuildCustomPresets();
        }

        private void RebuildCustomPresets()
        {
            if (_customPresets == null) return;

            _customPresets.SuspendLayout();

            var existing = new List<Control>();
            foreach (Control control in _customPresets.Controls)
                existing.Add(control);
            foreach (var control in existing)
                control.Dispose();
            _customPresets.Controls.Clear();

            foreach (var preset in StateService.Current.CustomPresets)
            {
                var saved = preset;
                var swatch = new Button
                {
                    Size = new Size(34, 34),
                    Margin = new Padding(0, 0, 6, 6),
                    BackColor = ColorUtil.FromHex(saved.Hex),
                    FlatStyle = FlatStyle.Flat,
                    TabStop = false
                };
                swatch.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
                _tooltip.SetToolTip(swatch, saved.Name);

                swatch.Click += (_, __) =>
                {
                    if (ColorUtil.TryParseHex(saved.Hex, out int r, out int g, out int b))
                        ApplyExactRgb(r, g, b, forceSend: true);
                };

                var menu = new ContextMenuStrip();
                menu.Items.Add("Delete preset", null, (_, __) =>
                {
                    StateService.Current.CustomPresets.Remove(saved);
                    StateService.SaveAsync();
                    RebuildCustomPresets();
                });
                swatch.ContextMenuStrip = menu;

                _customPresets.Controls.Add(swatch);
            }

            _lastCustomPresetCount = StateService.Current.CustomPresets.Count;
            _customPresets.ResumeLayout();
        }

        private void UpdatePowerButton()
        {
            bool on = StateService.Current.PowerOn;
            _powerButton.Text = on ? "Power: On" : "Power: Off";
            _powerButton.BackColor = on
                ? Color.FromArgb(40, 120, 70)
                : Color.FromArgb(55, 55, 64);
        }

        // ---------------------------------------------------------------- wheel

        private void BuildWheelBitmap()
        {
            int size = _colorWheel.Width;
            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);

            var data = bitmap.LockBits(
                new Rectangle(0, 0, size, size),
                ImageLockMode.WriteOnly,
                PixelFormat.Format32bppArgb);

            var pixels = new int[size * size];
            float center = size / 2f;
            float radius = size / 2f - 2f;

            for (int y = 0; y < size; y++)
            {
                float dy = y - center;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float distance = MathF.Sqrt(dx * dx + dy * dy);
                    if (distance > radius) continue;

                    float angle = MathF.Atan2(dy, dx) * 180f / MathF.PI;
                    if (angle < 0) angle += 360f;

                    var (r, g, b) = ColorUtil.HsvToRgb((int)angle, (int)(distance / radius * 1000f));
                    pixels[y * size + x] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | b;
                }
            }

            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            bitmap.UnlockBits(data);

            _wheelBitmap?.Dispose();
            _wheelBitmap = bitmap;
        }

        private void Wheel_Paint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (_wheelBitmap != null)
                g.DrawImage(_wheelBitmap, 0, 0, _colorWheel.Width, _colorWheel.Height);

            // Marker for the currently selected hue/saturation.
            float radius = _colorWheel.Width / 2f - 2f;
            float angleRad = _hue * MathF.PI / 180f;
            float r = _sat / 1000f * radius;
            float px = _colorWheel.Width / 2f + MathF.Cos(angleRad) * r;
            float py = _colorWheel.Height / 2f + MathF.Sin(angleRad) * r;

            using var outer = new Pen(Color.Black, 3f);
            using var inner = new Pen(Color.White, 1.6f);
            g.DrawEllipse(outer, px - 7, py - 7, 14, 14);
            g.DrawEllipse(inner, px - 6, py - 6, 12, 12);
        }

        private void Wheel_MouseDown(object? sender, MouseEventArgs e)
        {
            _dragging = true;
            PickFromWheel(e.Location, forceSend: true);
        }

        private void Wheel_MouseMove(object? sender, MouseEventArgs e)
        {
            if (_dragging) PickFromWheel(e.Location, forceSend: false);
        }

        private void PickFromWheel(Point point, bool forceSend)
        {
            int size = _colorWheel.Width;
            float center = size / 2f;
            float radius = center - 2f;

            float dx = point.X - center;
            float dy = point.Y - center;
            float distance = MathF.Sqrt(dx * dx + dy * dy);
            if (distance > radius) return;

            float angle = MathF.Atan2(dy, dx) * 180f / MathF.PI;
            if (angle < 0) angle += 360f;

            int hue = (int)MathF.Round(angle) % 360;
            int sat = (int)MathF.Round(distance / radius * 1000f);
            ApplyColor(hue, sat, forceSend);
        }

        private void ApplyColor(int hue, int sat, bool forceSend, (int r, int g, int b)? exact = null)
        {
            _hue = hue;
            _sat = sat;

            var rgb = exact ?? ColorUtil.HsvToRgb(hue, sat);
            _r = Math.Clamp(rgb.r, 0, 255);
            _g = Math.Clamp(rgb.g, 0, 255);
            _b = Math.Clamp(rgb.b, 0, 255);

            var state = StateService.Current;
            state.Hue = hue;
            state.Saturation = sat;
            state.LastR = _r;
            state.LastG = _g;
            state.LastB = _b;
            state.LastHex = ColorUtil.ToHex(_r, _g, _b);
            state.ModeActive = false;
            state.ColorMode = 0;
            StateService.SaveAsync();

            UpdatePreview();
            _colorWheel.Invalidate();

            // Any colour interaction switches the light on; keep the flag and
            // the power frame in step with that.
            PowerState.EnsureOn(_ble);

            var now = DateTime.UtcNow;
            if (!forceSend && (now - _lastSend).TotalMilliseconds < 45) return;
            _lastSend = now;
            _ = _ble.SendAsync(Frame.HsvColor(hue, sat));
        }

        private void Preset_Click(object? sender, EventArgs e)
        {
            if (sender is not Button { Tag: int index } || index < 0 || index >= PresetColors.Length) return;

            var color = PresetColors[index];
            var (hue, sat) = ColorUtil.RgbToHsvScaled(color.R, color.G, color.B);
            ApplyColor(hue, sat, forceSend: true);
        }

        // ----------------------------------------------------------- warm / cool

        private void ApplyWarmCold()
        {
            if (_syncing) return;

            var state = StateService.Current;
            state.ColorMode = 1;
            state.WarmColdAngle = _warmCold.Angle;
            state.ModeActive = false;

            var (hue, sat) = WarmColdRing.ColourForAngle(_warmCold.Angle);
            var (r, g, b) = ColorUtil.HsvToRgb(hue, sat);
            state.Hue = hue;
            state.Saturation = sat;
            state.LastR = r;
            state.LastG = g;
            state.LastB = b;
            state.LastHex = ColorUtil.ToHex(r, g, b);
            _hue = hue;
            _sat = sat;
            _r = r;
            _g = g;
            _b = b;
            StateService.SaveAsync();

            UpdateWarmColdLabel();
            UpdatePreview();
            _colorWheel.Invalidate();

            PowerState.EnsureOn(_ble);

            var now = DateTime.UtcNow;
            if ((now - _lastSend).TotalMilliseconds < 45) return;
            _lastSend = now;

            // The stock app sends the angle first, then the derived colour.
            _ = _ble.SendAsync(Frame.WarmColdRing(_warmCold.Angle));
            _ = _ble.SendAsync(Frame.WarmColdColor(hue, sat));
        }

        private void UpdateWarmColdLabel()
        {
            int angle = _warmCold.Angle;
            string tone = angle < 45 || angle > 315 ? "Cool"
                        : angle < 135 ? "Neutral"
                        : angle <= 225 ? "Warm"
                        : "Neutral";

            _warmColdValue.Text = $"Angle {angle}°\r\n{tone}";
        }

        // -------------------------------------------------------------- preview

        private void UpdatePreview()
        {
            _preview.BackColor = Color.FromArgb(_r, _g, _b);

            string hex = ColorUtil.ToHex(_r, _g, _b);
            _previewLabel.Text = $"{hex}\r\nHue {_hue}°  Sat {_sat}";

            bool previous = _syncing;
            _syncing = true;
            try
            {
                if (_hexBox != null && _hexBox.Text != hex)
                    _hexBox.Text = hex;

                if (_rBox != null && _rBox.Value != _r) _rBox.Value = _r;
                if (_gBox != null && _gBox.Value != _g) _gBox.Value = _g;
                if (_bBox != null && _bBox.Value != _b) _bBox.Value = _b;
            }
            finally
            {
                _syncing = previous;
            }

            UpdatePowerButton();
        }

        public void SyncFromState()
        {
            var state = StateService.Current;

            _syncing = true;
            try
            {
                _hue = Math.Clamp(state.Hue, 0, 359);
                _sat = Math.Clamp(state.Saturation, 0, 1000);

                // Prefer the exact stored colour; fall back to HSV for state
                // files written before v2 added LastHex.
                if (ColorUtil.TryParseHex(state.LastHex, out int r, out int g, out int b))
                {
                    _r = r;
                    _g = g;
                    _b = b;
                }
                else
                {
                    // State written before v2 only has HSV; derive and persist
                    // the exact colour so the next launch can show it verbatim.
                    (_r, _g, _b) = ColorUtil.HsvToRgb(_hue, _sat);
                    state.LastR = _r;
                    state.LastG = _g;
                    state.LastB = _b;
                    state.LastHex = ColorUtil.ToHex(_r, _g, _b);
                    StateService.SaveAsync();
                }

                if (state.LastR != _r || state.LastG != _g || state.LastB != _b)
                {
                    state.LastR = _r;
                    state.LastG = _g;
                    state.LastB = _b;
                    state.LastHex = ColorUtil.ToHex(_r, _g, _b);
                    StateService.SaveAsync();
                }

                int brightness = Math.Clamp(state.Brightness, _brightnessSlider.Minimum, _brightnessSlider.Maximum);
                if (_brightnessSlider.Value != brightness)
                    _brightnessSlider.Value = brightness;
                _brightnessValue.Text = brightness.ToString();

                _warmCold.Angle = Math.Clamp(state.WarmColdAngle, 0, 360);
            }
            finally
            {
                _syncing = false;
            }

            UpdateWarmColdLabel();
            UpdatePreview();
            _colorWheel.Invalidate();
            RebuildCustomPresets();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);

            if (!Visible) return;
            if (_lastCustomPresetCount != StateService.Current.CustomPresets.Count)
                RebuildCustomPresets();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                PowerState.Changed -= UpdatePowerButton;
                _brightnessDebounce.Dispose();
                _tooltip.Dispose();
                _wheelBitmap?.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
