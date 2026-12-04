using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    public sealed class ModePanel : UserControl
    {
        private readonly BleService _ble;

        private ListBox _groups = null!;
        private ListBox _modes = null!;
        private TextBox _search = null!;
        private Label _status = null!;

        private readonly List<int> _visibleModeNumbers = new();
        private bool _suppressSelection;

        public ModePanel(BleService ble)
        {
            _ble = ble;
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(30, 30, 36);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9.5f);

            BuildUi();
            LoadGroup(0);
        }

        private void BuildUi()
        {
            var title = new Label
            {
                Text = "Modes",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = Color.White,
                Location = new Point(24, 16),
                Size = new Size(300, 32)
            };
            Controls.Add(title);

            var subtitle = new Label
            {
                Text = "117 built-in effects across 7 groups. Selecting a mode switches the light to that effect.",
                ForeColor = Color.Gray,
                Location = new Point(26, 50),
                Size = new Size(600, 20)
            };
            Controls.Add(subtitle);

            _groups = new ListBox
            {
                Location = new Point(24, 84),
                Size = new Size(200, 380),
                BackColor = Color.FromArgb(38, 38, 45),
                ForeColor = Color.Gainsboro,
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false
            };
            foreach (var label in ModeNames.TabLabels)
                _groups.Items.Add(label);
            _groups.SelectedIndexChanged += (_, __) =>
            {
                if (_search.Text.Length == 0) LoadGroup(_groups.SelectedIndex);
            };
            Controls.Add(_groups);

            _search = new TextBox
            {
                Location = new Point(244, 84),
                Size = new Size(380, 26),
                BackColor = Color.FromArgb(45, 45, 52),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                PlaceholderText = "Search all 117 modes…"
            };
            _search.TextChanged += (_, __) =>
            {
                if (_search.Text.Trim().Length == 0) LoadGroup(Math.Max(0, _groups.SelectedIndex));
                else LoadSearch(_search.Text.Trim());
            };
            Controls.Add(_search);

            _modes = new ListBox
            {
                Location = new Point(244, 118),
                Size = new Size(380, 346),
                BackColor = Color.FromArgb(38, 38, 45),
                ForeColor = Color.Gainsboro,
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 26
            };
            _modes.DrawItem += Modes_DrawItem;
            _modes.SelectedIndexChanged += Modes_SelectedIndexChanged;
            Controls.Add(_modes);

            var backButton = new Button
            {
                Text = "Back to static colour",
                Location = new Point(244, 474),
                Size = new Size(180, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White
            };
            backButton.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            backButton.Click += (_, __) =>
            {
                var state = StateService.Current;
                state.ModeActive = false;
                StateService.SaveAsync();
                PowerState.EnsureOn(_ble);
                if (state.ColorMode == 1)
                {
                    int angle = Math.Clamp(state.WarmColdAngle, 0, 360);
                    var (hue, sat) = WarmColdRing.ColourForAngle(angle);
                    _ = _ble.SendAsync(Frame.WarmColdRing(angle));
                    _ = _ble.SendAsync(Frame.WarmColdColor(hue, sat));
                }
                else
                {
                    _ = _ble.SendAsync(Frame.HsvColor(state.Hue, state.Saturation));
                }
                _ = _ble.SendAsync(Frame.Brightness(state.Brightness));
                _status.Text = "Back to static colour.";
            };
            Controls.Add(backButton);

            _status = new Label
            {
                Location = new Point(24, 474),
                Size = new Size(210, 80),
                ForeColor = Color.Gray,
                Text = ""
            };
            Controls.Add(_status);
        }

        // ------------------------------------------------------------- listing

        private void LoadGroup(int groupIndex)
        {
            if (groupIndex < 0 || groupIndex >= ModeNames.TabRanges.Length) return;

            var (start, end) = ModeNames.TabRanges[groupIndex];
            var numbers = new List<int>();
            for (int n = start; n <= end; n++) numbers.Add(n);
            FillList(numbers);

            if (_groups.SelectedIndex != groupIndex)
            {
                _suppressSelection = true;
                _groups.SelectedIndex = groupIndex;
                _suppressSelection = false;
            }
        }

        private void LoadSearch(string text)
        {
            var numbers = new List<int>();
            for (int n = 1; n <= ModeNames.Names.Length; n++)
            {
                if (ModeNames.Names[n - 1].Contains(text, StringComparison.OrdinalIgnoreCase))
                    numbers.Add(n);
            }
            FillList(numbers);
            _status.Text = $"{numbers.Count} match(es)";
        }

        private void FillList(List<int> numbers)
        {
            _suppressSelection = true;
            _modes.BeginUpdate();
            _modes.Items.Clear();
            _visibleModeNumbers.Clear();

            foreach (int n in numbers)
            {
                _visibleModeNumbers.Add(n);
                _modes.Items.Add($"{n}. {ModeNames.Names[n - 1]}");
            }

            _modes.EndUpdate();
            _suppressSelection = false;
        }

        private void Modes_DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _modes.Items.Count) return;

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (var background = new SolidBrush(selected ? Color.FromArgb(60, 90, 150) : Color.FromArgb(38, 38, 45)))
                e.Graphics.FillRectangle(background, e.Bounds);

            TextRenderer.DrawText(
                e.Graphics,
                _modes.Items[e.Index]?.ToString() ?? "",
                e.Font ?? Font,
                e.Bounds,
                Color.Gainsboro,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        private void Modes_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (_suppressSelection) return;
            if (_modes.SelectedIndex < 0 || _modes.SelectedIndex >= _visibleModeNumbers.Count) return;

            int modeNumber = _visibleModeNumbers[_modes.SelectedIndex];
            int modeIndex = modeNumber - 1; // protocol is 0-based

            var state = StateService.Current;
            state.ModeIndex = modeIndex;
            state.ModeActive = true;
            StateService.SaveAsync();

            PowerState.EnsureOn(_ble);
            _ = _ble.SendAsync(Frame.ModeIndex(modeIndex));
            _status.Text = $"Mode {modeNumber}: {ModeNames.Names[modeIndex]}";
        }

        // -------------------------------------------------------------- state

        public void SyncFromState()
        {
            var state = StateService.Current;
            if (!state.ModeActive) return;

            int modeNumber = Math.Clamp(state.ModeIndex + 1, 1, ModeNames.Names.Length);
            int group = ModeNames.GetTabForMode(modeNumber);

            _search.Text = "";
            LoadGroup(group);

            int index = _visibleModeNumbers.IndexOf(modeNumber);
            if (index < 0) return;

            _suppressSelection = true;
            _modes.SelectedIndex = index;
            _suppressSelection = false;
        }
    }
}
