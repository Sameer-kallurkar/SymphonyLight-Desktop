using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    /// <summary>Creates a 2–3 colour palette for the reactive effects.</summary>
    public sealed class ThemeEditorDialog : Form
    {
        private readonly TextBox _name;
        private readonly Button[] _swatches = new Button[3];
        private readonly TextBox[] _hex = new TextBox[3];
        private readonly Label[] _hexHints = new Label[3];
        private readonly CheckBox _useThird;
        private readonly Color[] _colors = { Color.Red, Color.Lime, Color.Blue };
        private bool _syncing;

        public SavedTheme? Result { get; private set; }

        public ThemeEditorDialog(SavedTheme? existing = null)
        {
            Text = existing == null ? "New reactive theme" : "Edit reactive theme";
            Size = new Size(450, 330);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(30, 30, 36);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9.5f);

            Controls.Add(new Label
            {
                Text = "Theme name",
                ForeColor = Color.Gray,
                Location = new Point(16, 14),
                Size = new Size(120, 18)
            });

            _name = new TextBox
            {
                Location = new Point(16, 36),
                Size = new Size(404, 26),
                BackColor = Color.FromArgb(45, 45, 52),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Text = existing?.Name ?? ""
            };
            Controls.Add(_name);

            for (int i = 0; i < 3; i++)
            {
                int index = i;
                int y = 76 + i * 40;

                Controls.Add(new Label
                {
                    Text = $"Colour {i + 1}",
                    ForeColor = Color.Gray,
                    Location = new Point(16, y + 4),
                    Size = new Size(70, 18)
                });

                var swatch = new Button
                {
                    Location = new Point(92, y),
                    Size = new Size(54, 28),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = _colors[i],
                    TabStop = false
                };
                swatch.FlatAppearance.BorderColor = Color.FromArgb(90, 90, 100);
                swatch.Click += (_, __) => PickColor(index);
                _swatches[i] = swatch;
                Controls.Add(swatch);

                var hex = new TextBox
                {
                    Location = new Point(156, y + 1),
                    Size = new Size(110, 26),
                    BackColor = Color.FromArgb(45, 45, 52),
                    ForeColor = Color.White,
                    BorderStyle = BorderStyle.FixedSingle,
                    Text = ColorUtil.ToHex(_colors[i].R, _colors[i].G, _colors[i].B)
                };
                hex.TextChanged += (_, __) => OnHexChanged(index);
                _hex[i] = hex;
                Controls.Add(hex);

                var hint = new Label
                {
                    Text = "click the swatch to pick",
                    ForeColor = Color.FromArgb(110, 110, 120),
                    Location = new Point(276, y + 5),
                    Size = new Size(150, 18)
                };
                _hexHints[i] = hint;
                Controls.Add(hint);
            }

            _useThird = new CheckBox
            {
                Text = "Use a third colour",
                ForeColor = Color.Gainsboro,
                Location = new Point(16, 156),
                Size = new Size(180, 22)
            };
            _useThird.CheckedChanged += (_, __) => EnableThird(_useThird.Checked);
            Controls.Add(_useThird);

            var ok = new Button
            {
                Text = "Save theme",
                Location = new Point(244, 236),
                Size = new Size(100, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(45, 110, 70),
                ForeColor = Color.White
            };
            ok.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            ok.Click += (_, __) => SaveTheme();

            var cancel = new Button
            {
                Text = "Cancel",
                Location = new Point(352, 236),
                Size = new Size(68, 30),
                DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White
            };
            cancel.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);

            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;

            Controls.Add(new Label
            {
                Text = "2–3 stops. Loudness moves through them; quiet passages fade toward white.",
                ForeColor = Color.FromArgb(110, 110, 120),
                Location = new Point(16, 196),
                Size = new Size(410, 30)
            });

            if (existing != null)
            {
                for (int i = 0; i < existing.Colors.Count && i < 3; i++)
                {
                    if (!ColorUtil.TryParseHex(existing.Colors[i], out int r, out int g, out int b)) continue;
                    _colors[i] = Color.FromArgb(r, g, b);
                    _swatches[i].BackColor = _colors[i];
                    _syncing = true;
                    _hex[i].Text = ColorUtil.ToHex(r, g, b);
                    _syncing = false;
                }
            }

            bool useThird = existing?.Colors.Count >= 3;
            _useThird.Checked = useThird;
            EnableThird(useThird);
        }

        private void EnableThird(bool enabled)
        {
            _swatches[2].Enabled = enabled;
            _hex[2].Enabled = enabled;
            _hexHints[2].Enabled = enabled;
        }

        private void PickColor(int index)
        {
            using var dialog = new ColorDialog
            {
                Color = _colors[index],
                FullOpen = true
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            _colors[index] = dialog.Color;
            _swatches[index].BackColor = dialog.Color;
            _syncing = true;
            _hex[index].Text = ColorUtil.ToHex(dialog.Color.R, dialog.Color.G, dialog.Color.B);
            _syncing = false;
        }

        private void OnHexChanged(int index)
        {
            if (_syncing) return;
            if (!ColorUtil.TryParseHex(_hex[index].Text, out int r, out int g, out int b)) return;

            _colors[index] = Color.FromArgb(r, g, b);
            _swatches[index].BackColor = _colors[index];
        }

        private void SaveTheme()
        {
            var colors = new List<string>
            {
                ColorUtil.ToHex(_colors[0].R, _colors[0].G, _colors[0].B),
                ColorUtil.ToHex(_colors[1].R, _colors[1].G, _colors[1].B)
            };

            if (_useThird.Checked)
                colors.Add(ColorUtil.ToHex(_colors[2].R, _colors[2].G, _colors[2].B));

            Result = new SavedTheme
            {
                Name = ThemeLibrary.UniqueName(_name.Text),
                Colors = colors
            };

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
