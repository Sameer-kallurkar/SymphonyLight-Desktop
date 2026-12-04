using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    public sealed class MainForm : Form
    {
        private readonly BleService _ble = new();
        private readonly ReactiveController _reactive;

        private NotifyIcon? _trayIcon;
        private Panel _content = null!;
        private Panel _sidebar = null!;
        private Label _sideStatus = null!;
        private ToolStripStatusLabel _statusLabel = null!;
        private ToolStripStatusLabel _connLabel = null!;

        private DevicePanel _devicePanel = null!;
        private ColorPanel _colorPanel = null!;
        private TimerPanel _timerPanel = null!;

        private readonly Dictionary<string, UserControl> _panels = new();
        private readonly Dictionary<string, NavButton> _navButtons = new();

        private readonly Font _navFont = new("Segoe UI", 9.5f);

        private Icon? _appIcon;
        private EventWaitHandle? _showEvent;
        private bool _exiting;
        private bool _shuttingDown;
        private bool _reconnecting;
        private int _replayInFlight;
        private bool _startHidden;
        private string _currentKey = "device";

        public MainForm() : this(startMinimized: false)
        {
        }

        public MainForm(bool startMinimized)
        {
            _startHidden = startMinimized;
            _reactive = new ReactiveController(_ble);

            Text = "SymphonyLight Controller";
            Size = new Size(1000, 720);
            MinimumSize = new Size(900, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(30, 30, 36);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9.5f);
            KeyPreview = true;

            _appIcon = LoadAppIcon();
            Icon = _appIcon;

            ApplySavedWindowBounds();

            // Startup is always session-fresh static colour mode: power on,
            // no dynamic mode, no warm/cool mode, and the Colour page open.
            // Persisted values are corrected before the panels are built.
            var launchState = StateService.Current;
            bool launchDirty = false;
            if (!launchState.PowerOn) { launchState.PowerOn = true; launchDirty = true; }
            if (launchState.ModeActive) { launchState.ModeActive = false; launchDirty = true; }
            if (launchState.ColorMode != 0) { launchState.ColorMode = 0; launchDirty = true; }
            if (launchState.LastPanel != "color") { launchState.LastPanel = "color"; launchDirty = true; }
            if (launchDirty) StateService.SaveAsync();

            BuildUi();

            // A hidden launch never goes through Show(), so create the window
            // handle now. That lets tray/single-instance callbacks marshal work
            // onto the UI thread before the window is first shown.
            if (startMinimized) _ = Handle;

            InitBle();
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) return icon;
            }
            catch { /* fall back below */ }

            return SystemIcons.Application;
        }

        /// <summary>Restore the last window rectangle, but only if it is still on a screen.</summary>
        private void ApplySavedWindowBounds()
        {
            var state = StateService.Current;
            if (state.WindowX == int.MinValue || state.WindowY == int.MinValue) return;

            var bounds = new Rectangle(state.WindowX, state.WindowY,
                Math.Max(MinimumSize.Width, state.WindowWidth),
                Math.Max(MinimumSize.Height, state.WindowHeight));

            bool onScreen = false;
            foreach (var screen in Screen.AllScreens)
            {
                if (screen.WorkingArea.IntersectsWith(bounds))
                {
                    onScreen = true;
                    break;
                }
            }

            if (!onScreen) return;

            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            if (state.WindowMaximized)
                WindowState = FormWindowState.Maximized;
        }

        private void SaveWindowState()
        {
            var state = StateService.Current;
            var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;

            if (bounds.Width >= MinimumSize.Width && bounds.Height >= MinimumSize.Height)
            {
                state.WindowX = bounds.X;
                state.WindowY = bounds.Y;
                state.WindowWidth = bounds.Width;
                state.WindowHeight = bounds.Height;
            }

            state.WindowMaximized = WindowState == FormWindowState.Maximized;
            state.LastPanel = _currentKey;
        }

        // ------------------------------------------------------------------ ui

        private void BuildUi()
        {
            _content = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(30, 30, 36)
            };

            _sidebar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 196,
                BackColor = Color.FromArgb(22, 22, 27)
            };

            _sidebar.Controls.Add(new Label
            {
                Text = "SymphonyLight",
                Font = new Font("Segoe UI Semibold", 13.5f),
                ForeColor = Color.White,
                Location = new Point(18, 18),
                Size = new Size(170, 30)
            });

            _sidebar.Controls.Add(new Label
            {
                Text = "LED controller",
                ForeColor = Color.FromArgb(110, 110, 120),
                Location = new Point(19, 46),
                Size = new Size(160, 20)
            });

            var keys = new[] { "device", "color", "mode", "mic", "music", "timer" };
            var labels = new[] { "Connect", "Colour", "Modes", "Microphone", "Music", "Schedule" };

            for (int i = 0; i < keys.Length; i++)
            {
                var button = new NavButton
                {
                    Text = labels[i],
                    Tag = keys[i],
                    Location = new Point(0, 88 + i * 46),
                    Size = new Size(196, 42),
                    Font = _navFont
                };
                button.Click += (_, __) => ShowPanel((string)button.Tag!);
                _navButtons[keys[i]] = button;
                _sidebar.Controls.Add(button);
            }

            _sideStatus = new Label
            {
                Text = "● Disconnected",
                ForeColor = Color.FromArgb(200, 110, 100),
                Location = new Point(19, 0),
                Size = new Size(160, 20),
                Anchor = AnchorStyles.Left | AnchorStyles.Bottom
            };
            _sideStatus.Location = new Point(19, _sidebar.Height - 64);
            _sidebar.Controls.Add(_sideStatus);

            _sidebar.Controls.Add(new Label
            {
                Text = "v" + (Application.ProductVersion.Split('.') is { Length: >= 2 } parts
                    ? $"{parts[0]}.{parts[1]}"
                    : Application.ProductVersion),
                ForeColor = Color.FromArgb(80, 80, 90),
                Location = new Point(19, _sidebar.Height - 34),
                Size = new Size(160, 20),
                Anchor = AnchorStyles.Left | AnchorStyles.Bottom
            });

            // ---- status strip ----------------------------------------------
            var statusStrip = new StatusStrip
            {
                BackColor = Color.FromArgb(24, 24, 30),
                ForeColor = Color.Gainsboro,
                SizingGrip = false
            };

            _statusLabel = new ToolStripStatusLabel("Ready")
            {
                ForeColor = Color.Gainsboro,
                Spring = true,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _connLabel = new ToolStripStatusLabel("Disconnected")
            {
                ForeColor = Color.FromArgb(200, 110, 100)
            };

            statusStrip.Items.Add(_statusLabel);
            statusStrip.Items.Add(_connLabel);

            // ---- panels ------------------------------------------------------
            _devicePanel = new DevicePanel(_ble);
            _colorPanel = new ColorPanel(_ble);
            var modePanel = new ModePanel(_ble);
            var micPanel = new MicPanel(_ble, _reactive);
            var musicPanel = new MusicPanel(_ble, _reactive);
            _timerPanel = new TimerPanel(_ble);

            _panels["device"] = _devicePanel;
            _panels["color"] = _colorPanel;
            _panels["mode"] = modePanel;
            _panels["mic"] = micPanel;
            _panels["music"] = musicPanel;
            _panels["timer"] = _timerPanel;

            foreach (var panel in _panels.Values)
            {
                panel.Dock = DockStyle.Fill;
                panel.Visible = false;
                _content.Controls.Add(panel);
            }

            // Fill control must be added first; then the docked chrome.
            Controls.Add(_content);
            Controls.Add(_sidebar);
            Controls.Add(statusStrip);

            ShowPanel(_panels.ContainsKey(StateService.Current.LastPanel)
                ? StateService.Current.LastPanel
                : "device");
        }

        private void ShowPanel(string key)
        {
            if (!_panels.ContainsKey(key)) return;

            foreach (var (name, panel) in _panels)
                panel.Visible = name == key;

            foreach (var (name, button) in _navButtons)
                button.Selected = name == key;

            if (_currentKey != key)
            {
                _currentKey = key;
                StateService.Current.LastPanel = key;
                StateService.SaveAsync();
            }

            // Keep keyboard focus off the sliders when a panel opens, so stray
            // arrow keys do not silently change a value.
            if (IsHandleCreated && _navButtons.TryGetValue(key, out var nav))
                BeginInvoke(new Action(() =>
                {
                    if (!_shuttingDown) nav.Focus();
                }));
        }

        // ----------------------------------------------------------------- ble

        private void InitBle()
        {
            _ble.Log += OnBleLog;
            _ble.ConnectionChanged += OnBleConnectionChanged;
            _ble.LinkLost += OnLinkLost;

            InitTrayIcon();
            StartSingleInstanceListener();

            if (StateService.Current.AutoConnect && HasSavedDevice())
                _ = AutoConnectAsync();
        }

        /// <summary>Listens for a second launch so it can bring this window to the front.</summary>
        private void StartSingleInstanceListener()
        {
            try
            {
                _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, SingleInstance.ShowEventName);
                _ = Task.Run(() =>
                {
                    while (!_shuttingDown)
                    {
                        try
                        {
                            if (!_showEvent.WaitOne(300)) continue;
                        }
                        catch (ObjectDisposedException)
                        {
                            return;
                        }

                        if (_shuttingDown) return;
                        Ui(RestoreWindow);
                    }
                });
            }
            catch
            {
                // Single-instance is a convenience; never block startup.
            }
        }

        private void OnBleLog(string message)
        {
            // Individual writes, notifications and advertisement packets already
            // fill the Connect tab's log.
            if (message.Contains("TX:", StringComparison.Ordinal) ||
                message.Contains("NOTIFY:", StringComparison.Ordinal) ||
                message.Contains("ADV ", StringComparison.Ordinal))
            {
                return;
            }

            Ui(() => _statusLabel.Text = message);
        }

        private void OnBleConnectionChanged(bool connected, string name) => Ui(() => OnConnectionChanged(connected, name));

        private void OnLinkLost(string name) => Ui(() =>
        {
            if (_exiting || !StateService.Current.AutoConnect) return;
            if (!Visible && _trayIcon != null)
                _trayIcon.ShowBalloonTip(2500, "SymphonyLight",
                    "Light disconnected — trying to reconnect…", ToolTipIcon.Warning);
            _ = TryAutoReconnectAsync();
        });

        /// <summary>
        /// Reconnects to the saved light, preferring the stored MAC address
        /// (works without a scan) and falling back to the Windows device id.
        /// </summary>
        private async Task<bool> ConnectSavedDeviceAsync()
        {
            var state = StateService.Current;

            if (!string.IsNullOrEmpty(state.DeviceAddress) &&
                BleService.TryParseBluetoothAddress(state.DeviceAddress, out ulong address, out _))
            {
                if (await _ble.ConnectByAddressAsync(address)) return true;
            }

            if (!string.IsNullOrEmpty(state.DeviceId))
                return await _ble.ConnectAsync(state.DeviceId);

            return false;
        }

        private static bool HasSavedDevice()
        {
            var state = StateService.Current;
            return !string.IsNullOrEmpty(state.DeviceAddress) || !string.IsNullOrEmpty(state.DeviceId);
        }

        /// <summary>
        /// Retries a few times with a growing delay after an unexpected drop, e.g.
        /// when the light was switched off and back on.
        /// </summary>
        private async Task TryAutoReconnectAsync()
        {
            if (_reconnecting) return;
            _reconnecting = true;
            try
            {
                for (int attempt = 1; attempt <= 3 && !_exiting; attempt++)
                {
                    if (!HasSavedDevice()) return;
                    if (_ble.IsConnected) return;

                    _statusLabel.Text = $"Reconnecting ({attempt}/3)…";
                    await Task.Delay(TimeSpan.FromSeconds(attempt * 2));
                    if (_exiting || _ble.IsConnected) return;

                    if (await ConnectSavedDeviceAsync())
                    {
                        _statusLabel.Text = "Reconnected.";
                        return;
                    }
                }

                if (!_exiting)
                    _statusLabel.Text = "Could not reconnect. Use Reconnect in the tray menu.";
            }
            finally
            {
                _reconnecting = false;
            }
        }

        private async Task AutoConnectAsync()
        {
            await Task.Delay(700);
            if (IsDisposed) return;

            if (!HasSavedDevice()) return;

            _statusLabel.Text = $"Connecting to {StateService.Current.DeviceName ?? "saved light"}…";
            bool ok = await ConnectSavedDeviceAsync();
            if (!ok)
                _statusLabel.Text = "Saved light not reachable. Open Connect to scan or enter its address.";
        }

        private void OnConnectionChanged(bool connected, string name)
        {
            _connLabel.Text = connected ? name : "Disconnected";
            _connLabel.ForeColor = connected ? Color.FromArgb(110, 220, 140) : Color.FromArgb(200, 110, 100);
            _sideStatus.Text = connected ? "● Connected" : "● Disconnected";
            _sideStatus.ForeColor = connected ? Color.FromArgb(110, 220, 140) : Color.FromArgb(200, 110, 100);

            if (_trayIcon != null)
            {
                string tip = connected ? $"SymphonyLight — connected to {name}" : "SymphonyLight — disconnected";
                _trayIcon.Text = tip.Length > 63 ? tip[..63] : tip;
            }

            if (connected)
            {
                _statusLabel.Text = $"Connected to {name}. Restoring last state…";
                StateService.Current.DeviceName = name;
                StateService.SaveAsync();
                _ = ReplayStateAsync();
            }
            else
            {
                _statusLabel.Text = "Disconnected.";
            }
        }

        private async Task ReplayStateAsync()
        {
            // A link-up can be reported twice (status change + ready); only let
            // one restore run so the light does not receive duplicate frames.
            if (Interlocked.CompareExchange(ref _replayInFlight, 1, 0) != 0) return;

            var state = StateService.Current;

            try
            {
                // Startup always returns to the static Colour panel. Power is
                // session-scoped, so make sure it is on; no power frame is sent.
                state.ModeActive = false;
                state.ColorMode = 0;
                if (!state.PowerOn)
                {
                    state.PowerOn = true;
                    PowerState.NotifyChanged();
                }
                StateService.SaveAsync();

                // Let the controller settle after discovery/init.
                await Task.Delay(250);

                // Prefer the exact saved hex; fall back to RGB/HSV only for a
                // state file written before LastHex existed.
                var (r, g, b) = ColorUtil.ResolveSavedRgb(
                    state.LastHex, state.LastR, state.LastG, state.LastB,
                    state.Hue, state.Saturation);
                string hex = ColorUtil.ToHex(r, g, b);

                // Same UI + protocol path as typing this value in the Hex box.
                // That updates the wheel/preview/state and sends the 0x04 frame.
                _colorPanel.ApplySavedHex(hex);
                await Task.Delay(120);

                await _ble.SendAsync(
                    Frame.Brightness(Math.Clamp(state.Brightness, 3, 1000)),
                    "restore brightness");

                // Schedules are automation, not a live mode; keep them.
                _timerPanel.SendSavedSchedule();

                _statusLabel.Text = $"Started in static colour mode — restored {hex}.";
            }
            finally
            {
                Volatile.Write(ref _replayInFlight, 0);
            }
        }

        // ----------------------------------------------------------------- tray

        private void InitTrayIcon()
        {
            _trayIcon = new NotifyIcon
            {
                Text = "SymphonyLight — disconnected",
                Visible = true,
                Icon = _appIcon ?? SystemIcons.Application
            };

            var menu = new ContextMenuStrip();
            menu.Items.Add("Open SymphonyLight", null, (_, __) => RestoreWindow());
            menu.Items.Add("Reconnect", null, (_, __) => _ = ReconnectAsync());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, __) => ExitApplication());

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (_, __) => RestoreWindow();
        }

        private void RestoreWindow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private async Task ReconnectAsync()
        {
            if (!HasSavedDevice())
            {
                _statusLabel.Text = "No saved light yet — open Connect to scan or enter an address.";
                return;
            }

            if (_ble.IsConnected) await _ble.DisconnectAsync();
            _statusLabel.Text = "Reconnecting…";
            await ConnectSavedDeviceAsync();
        }

        private void ExitApplication()
        {
            _exiting = true;
            Close();
        }

        // ------------------------------------------------------------- lifecycle

        private void Ui(Action action)
        {
            if (_shuttingDown || IsDisposed || !IsHandleCreated) return;
            BeginInvoke(action);
        }

        /// <summary>
        /// Suppresses the first Show() when the app was launched with
        /// <c>--minimized</c>/<c>--tray</c>, so it boots directly to the tray.
        /// </summary>
        protected override void SetVisibleCore(bool value)
        {
            if (value && _startHidden)
            {
                _startHidden = false;
                base.SetVisibleCore(false);
                return;
            }

            base.SetVisibleCore(value);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveWindowState();
            StateService.Save();

            if (!_exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                _trayIcon?.ShowBalloonTip(1500, "SymphonyLight",
                    "Still running in the tray. Double-click the icon to reopen.", ToolTipIcon.Info);
                return;
            }

            base.OnFormClosing(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized)
                Hide();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Force one full repaint after the initial layout settles.
            Invalidate(true);
            _sidebar.Invalidate(true);
            _content.Invalidate(true);

            if (_navButtons.TryGetValue(_currentKey, out var nav))
                nav.Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.Control) == Keys.Control)
            {
                string[] keys = { "device", "color", "mode", "mic", "music", "timer" };
                Keys code = keyData & Keys.KeyCode;

                if (code >= Keys.D1 && code <= Keys.D6)
                {
                    int index = (int)code - (int)Keys.D1;
                    ShowPanel(keys[index]);
                    return true;
                }

                if (code == Keys.Tab)
                {
                    int index = Array.IndexOf(keys, _currentKey);
                    int step = (keyData & Keys.Shift) == Keys.Shift ? keys.Length - 1 : 1;
                    ShowPanel(keys[(index + step + keys.Length) % keys.Length]);
                    return true;
                }
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _shuttingDown = true;

                _ble.Log -= OnBleLog;
                _ble.ConnectionChanged -= OnBleConnectionChanged;
                _ble.LinkLost -= OnLinkLost;

                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                }

                _reactive.Dispose();
                _ble.Dispose();
                _navFont.Dispose();

                _showEvent?.Dispose();

                if (_appIcon != null && !ReferenceEquals(_appIcon, SystemIcons.Application))
                    _appIcon.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
