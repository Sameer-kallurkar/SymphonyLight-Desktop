using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    /// <summary>
    /// Shared "Reactive colour" picker used by the Microphone and Music pages.
    /// It persists its selection per page and configures the shared controller.
    /// </summary>
    public sealed class ThemeSelector : UserControl
    {
        private readonly ReactiveController _reactive;
        private readonly bool _forMusic;

        private RadioButton _rbRainbow = null!;
        private RadioButton _rbCurrent = null!;
        private RadioButton _rbTheme = null!;
        private ComboBox _themes = null!;
        private Panel _preview = null!;
        private Button _save = null!;
        private Button _delete = null!;

        private bool _syncing;

        /// <summary>Raised when the user changes the source, palette or theme list.</summary>
        public event Action? Changed;

        public ThemeSelector(ReactiveController reactive, bool forMusic)
        {
            _reactive = reactive;
            _forMusic = forMusic;

            Size = new Size(430, 180);
            BackColor = Color.FromArgb(30, 30, 36);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9.5f);

            BuildUi();
            SyncFromState();
        }

        private AppState State => StateService.Current;

        private int Mode
        {
            get => _forMusic ? State.MusicThemeMode : State.MicThemeMode;
            set
            {
                if (_forMusic) State.MusicThemeMode = value;
                else State.MicThemeMode = value;
            }
        }

        private string? ThemeName
        {
            get => _forMusic ? State.MusicThemeName : State.MicThemeName;
            set
            {
                if (_forMusic) State.MusicThemeName = value;
                else State.MicThemeName = value;
            }
        }

        private void BuildUi()
        {
            var group = new GroupBox
            {
                Text = "Reactive colour",
                Dock = DockStyle.Fill,
                ForeColor = Color.Gainsboro
            };

            _rbRainbow = new RadioButton
            {
                Text = "Rainbow",
                Location = new Point(14, 24),
                Size = new Size(120, 22),
                ForeColor = Color.Gainsboro
            };
            _rbRainbow.CheckedChanged += (_, __) => { if (_rbRainbow.Checked) SelectMode(ReactiveColourSource.Rainbow); };

            _rbCurrent = new RadioButton
            {
                Text = "Current colour",
                Location = new Point(14, 50),
                Size = new Size(150, 22),
                ForeColor = Color.Gainsboro
            };
            _rbCurrent.CheckedChanged += (_, __) => { if (_rbCurrent.Checked) SelectMode(ReactiveColourSource.CurrentColour); };

            _rbTheme = new RadioButton
            {
                Text = "Theme",
                Location = new Point(14, 76),
                Size = new Size(76, 22),
                ForeColor = Color.Gainsboro
            };
            _rbTheme.CheckedChanged += (_, __) => { if (_rbTheme.Checked) SelectMode(ReactiveColourSource.Theme); };

            _themes = new ComboBox
            {
                Location = new Point(96, 74),
                Size = new Size(220, 26),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = Color.FromArgb(45, 45, 52),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            _themes.SelectedIndexChanged += (_, __) => OnThemeSelected();

            _preview = new Panel
            {
                Location = new Point(324, 74),
                Size = new Size(90, 26),
                BackColor = Color.FromArgb(38, 38, 45)
            };
            _preview.Paint += Preview_Paint;

            _save = new Button
            {
                Text = "New theme…",
                Location = new Point(96, 108),
                Size = new Size(110, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White
            };
            _save.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            _save.Click += (_, __) => SaveTheme();

            _delete = new Button
            {
                Text = "Delete theme",
                Location = new Point(214, 108),
                Size = new Size(110, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White
            };
            _delete.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            _delete.Click += (_, __) => DeleteTheme();

            group.Controls.Add(_rbRainbow);
            group.Controls.Add(_rbCurrent);
            group.Controls.Add(_rbTheme);
            group.Controls.Add(_themes);
            group.Controls.Add(_preview);
            group.Controls.Add(_save);
            group.Controls.Add(_delete);
            group.Controls.Add(new Label
            {
                Text = "Themes are 2–3 colour palettes. Loudness moves through the stops.",
                ForeColor = Color.FromArgb(110, 110, 120),
                Location = new Point(14, 142),
                Size = new Size(400, 30)
            });

            Controls.Add(group);
        }

        // --------------------------------------------------------------- state

        public void SyncFromState()
        {
            _syncing = true;
            try
            {
                RefreshThemes(ThemeName);

                var source = (ReactiveColourSource)Math.Clamp(Mode, 0, 2);
                _rbRainbow.Checked = source == ReactiveColourSource.Rainbow;
                _rbCurrent.Checked = source == ReactiveColourSource.CurrentColour;
                _rbTheme.Checked = source == ReactiveColourSource.Theme;

                UpdateEnabledState();
                _preview.Invalidate();
            }
            finally
            {
                _syncing = false;
            }
        }

        /// <summary>Pushes the selected source/palette into the shared controller.</summary>
        public void ApplyTo(ReactiveController controller)
        {
            var source = (ReactiveColourSource)Math.Clamp(Mode, 0, 2);
            var palette = source == ReactiveColourSource.Theme
                ? (_themes.SelectedItem as ThemeChoice)?.Colors
                : null;

            controller.Configure(source, palette);
        }

        private void SelectMode(ReactiveColourSource source)
        {
            if (_syncing) return;

            Mode = (int)source;
            ThemeName = (_themes.SelectedItem as ThemeChoice)?.Name;
            StateService.SaveAsync();

            UpdateEnabledState();
            _preview.Invalidate();
            Changed?.Invoke();
        }

        private void OnThemeSelected()
        {
            if (_syncing) return;

            if (_themes.SelectedItem is not ThemeChoice theme) return;

            ThemeName = theme.Name;
            if (_rbTheme.Checked) Mode = (int)ReactiveColourSource.Theme;
            StateService.SaveAsync();

            UpdateEnabledState();
            _preview.Invalidate();
            Changed?.Invoke();
        }

        private void UpdateEnabledState()
        {
            bool themeMode = _rbTheme.Checked;
            _themes.Enabled = themeMode;
            _preview.Enabled = themeMode;

            bool custom = themeMode && (_themes.SelectedItem as ThemeChoice)?.IsCustom == true;
            _delete.Enabled = custom;
        }

        private void RefreshThemes(string? preferred)
        {
            var themes = ThemeLibrary.All();

            _themes.BeginUpdate();
            _themes.Items.Clear();
            foreach (var theme in themes)
                _themes.Items.Add(theme);
            _themes.EndUpdate();

            int index = 0;
            if (!string.IsNullOrWhiteSpace(preferred))
            {
                for (int i = 0; i < themes.Count; i++)
                {
                    if (string.Equals(themes[i].Name, preferred, StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                }
            }

            if (themes.Count > 0)
                _themes.SelectedIndex = index;
        }

        private void SaveTheme()
        {
            using var dialog = new ThemeEditorDialog();
            var owner = FindForm();
            if (dialog.ShowDialog(owner ?? (IWin32Window)this) != DialogResult.OK || dialog.Result == null) return;

            var theme = dialog.Result;
            State.CustomThemes.Add(theme);
            ThemeName = theme.Name;
            Mode = (int)ReactiveColourSource.Theme;
            StateService.SaveAsync();

            _syncing = true;
            try
            {
                RefreshThemes(theme.Name);
                _rbTheme.Checked = true;
                UpdateEnabledState();
                _preview.Invalidate();
            }
            finally
            {
                _syncing = false;
            }

            Changed?.Invoke();
        }

        private void DeleteTheme()
        {
            if (_themes.SelectedItem is not ThemeChoice { IsCustom: true } theme) return;

            var answer = MessageBox.Show(this,
                $"Delete the theme \"{theme.Name}\"?",
                "Delete theme", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes) return;

            State.CustomThemes.RemoveAll(t =>
                string.Equals(t.Name, theme.Name, StringComparison.OrdinalIgnoreCase));

            ThemeName = null;
            StateService.SaveAsync();

            _syncing = true;
            try
            {
                RefreshThemes(null);
                UpdateEnabledState();
                _preview.Invalidate();
            }
            finally
            {
                _syncing = false;
            }

            Changed?.Invoke();
        }

        // ------------------------------------------------------------- painting

        private void Preview_Paint(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var bounds = new Rectangle(0, 0, _preview.Width - 1, _preview.Height - 1);
            var palette = (_themes.SelectedItem as ThemeChoice)?.Colors;

            if (palette == null || palette.Count == 0)
            {
                using var rainbow = new LinearGradientBrush(bounds,
                    Color.FromArgb(255, 60, 60), Color.FromArgb(80, 120, 255), 0f);
                g.FillRectangle(rainbow, bounds);
            }
            else if (palette.Count == 1)
            {
                using var brush = new SolidBrush(palette[0]);
                g.FillRectangle(brush, bounds);
            }
            else
            {
                int width = Math.Max(1, bounds.Width / palette.Count);
                for (int i = 0; i < palette.Count; i++)
                {
                    int x = i * width;
                    int w = i == palette.Count - 1 ? bounds.Width - x : width;
                    using var brush = new SolidBrush(palette[i]);
                    g.FillRectangle(brush, new Rectangle(x, 0, w, bounds.Height));
                }
            }

            using var pen = new Pen(Color.FromArgb(80, 80, 90));
            g.DrawRectangle(pen, bounds);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) SyncFromState();
        }
    }
}
