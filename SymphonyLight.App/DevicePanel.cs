using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    public sealed class DevicePanel : UserControl
    {
        private static readonly string[] LightNameHints =
        {
            "symphony", "color", "colour", "light", "led", "lamp", "bulb", "rgb",
            "lenze", "elk", "triones", "lednet", "magic", "dream", "happy"
        };

        private readonly BleService _ble;

        private ListView _devices = null!;
        private Label _status = null!;
        private ListBox _log = null!;
        private Button _scanButton = null!;
        private Button _stopButton = null!;
        private Button _connectButton = null!;
        private Button _disconnectButton = null!;
        private Button _connectAddressButton = null!;
        private TextBox _addressBox = null!;
        private CheckBox _lightOnly = null!;
        private CheckBox _autoConnect = null!;
        private CheckBox _autoStart = null!;
        private CheckBox _startMinimized = null!;

        private readonly Dictionary<string, ListViewItem> _items = new();
        private bool _scanning;
        private bool _scanCompleted;
        private bool _busy;
        private int _logCursor;

        public DevicePanel(BleService ble)
        {
            _ble = ble;
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(30, 30, 36);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9.5f);

            BuildUi();
            HookBle();

            _autoConnect.Checked = StateService.Current.AutoConnect;
            _autoStart.Checked = AutoStart.IsEnabled();
            _startMinimized.Checked = StateService.Current.StartMinimized;

            // Keep an existing Run entry in sync with the chosen startup mode.
            if (_autoStart.Checked) AutoStart.SetEnabled(true);

            if (!string.IsNullOrEmpty(StateService.Current.DeviceAddress))
                _addressBox.Text = StateService.Current.DeviceAddress;

            // The panel is usually built before it is first shown, so auto-connect
            // can complete while the handle does not exist. Catch up on show.
            HandleCreated += (_, __) => SyncFromService();
            SyncFromService();
        }

        // ------------------------------------------------------------------ ui

        private void BuildUi()
        {
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 82,
                BackColor = Color.FromArgb(30, 30, 36)
            };
            header.Controls.Add(new Label
            {
                Text = "Connect",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = Color.White,
                Location = new Point(24, 14),
                Size = new Size(300, 32)
            });
            header.Controls.Add(new Label
            {
                Text = "Scan for live Bluetooth LE advertisements, or enter a MAC address to connect directly.",
                ForeColor = Color.Gray,
                Location = new Point(26, 48),
                Size = new Size(600, 20)
            });

            var toolbar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 86,
                BackColor = Color.FromArgb(30, 30, 36)
            };

            _scanButton = MakeButton("Scan", 24, 6, 90);
            _scanButton.Click += (_, __) => StartScan();

            _stopButton = MakeButton("Stop", 122, 6, 80);
            _stopButton.Click += (_, __) => StopScan();

            _connectButton = MakeButton("Connect", 210, 6, 100);
            _connectButton.Click += (_, __) => _ = ConnectSelectedAsync();

            _disconnectButton = MakeButton("Disconnect", 318, 6, 110);
            _disconnectButton.Click += async (_, __) => await _ble.DisconnectAsync();

            _lightOnly = new CheckBox
            {
                Text = "Only light-like names",
                Location = new Point(444, 13),
                Size = new Size(190, 22),
                ForeColor = Color.Gainsboro
            };
            _lightOnly.CheckedChanged += (_, __) => RebuildList();

            var radioButton = MakeButton("Check radio", 648, 6, 130);
            radioButton.Click += (_, __) => _ = _ble.LogRadioAsync();

            // ---- direct MAC address ------------------------------------------
            var addressCaption = new Label
            {
                Text = "Direct address",
                ForeColor = Color.Gray,
                Location = new Point(24, 56),
                Size = new Size(120, 20)
            };

            _addressBox = new TextBox
            {
                Location = new Point(148, 50),
                Size = new Size(200, 26),
                BackColor = Color.FromArgb(45, 45, 52),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9.5f),
                PlaceholderText = "FF:FF:10:F7:49:75",
                MaxLength = 24
            };
            _addressBox.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                _ = ConnectAddressAsync();
            };

            _connectAddressButton = MakeButton("Connect address", 358, 50, 150);
            _connectAddressButton.Click += (_, __) => _ = ConnectAddressAsync();

            var addressHint = new Label
            {
                Text = "MAC — no scan needed",
                ForeColor = Color.FromArgb(110, 110, 120),
                Location = new Point(518, 56),
                Size = new Size(220, 20)
            };

            toolbar.Controls.Add(_scanButton);
            toolbar.Controls.Add(_stopButton);
            toolbar.Controls.Add(_connectButton);
            toolbar.Controls.Add(_disconnectButton);
            toolbar.Controls.Add(_lightOnly);
            toolbar.Controls.Add(radioButton);
            toolbar.Controls.Add(addressCaption);
            toolbar.Controls.Add(_addressBox);
            toolbar.Controls.Add(_connectAddressButton);
            toolbar.Controls.Add(addressHint);

            _devices = new DarkListView
            {
                Dock = DockStyle.Fill,
                MultiSelect = false,
                HideSelection = false
            };
            _devices.Columns.Add("Device", 290);
            _devices.Columns.Add("Signal", 85);
            _devices.Columns.Add("Address", 170);
            _devices.Columns.Add("Source", 220);
            _devices.DoubleClick += (_, __) => _ = ConnectSelectedAsync();
            _devices.SelectedIndexChanged += (_, __) => UpdateButtons();

            var logPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 150,
                BackColor = Color.FromArgb(30, 30, 36)
            };

            var logHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 24,
                BackColor = Color.FromArgb(30, 30, 36)
            };

            logHeader.Controls.Add(new Label
            {
                Text = "Bluetooth log",
                Dock = DockStyle.Fill,
                ForeColor = Color.Gray,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(24, 0, 0, 0)
            });

            var clearLog = new Button
            {
                Text = "Clear",
                Dock = DockStyle.Right,
                Width = 70,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(45, 45, 52),
                ForeColor = Color.Gainsboro
            };
            clearLog.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 80);
            clearLog.Click += (_, __) => _log.Items.Clear();
            logHeader.Controls.Add(clearLog);

            var logBody = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24, 0, 24, 8)
            };

            _log = new ListBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(22, 22, 27),
                ForeColor = Color.FromArgb(150, 200, 160),
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.5f),
                HorizontalScrollbar = true
            };
            logBody.Controls.Add(_log);

            logPanel.Controls.Add(logBody);
            logPanel.Controls.Add(logHeader);

            _status = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 28,
                Text = "Not connected.",
                ForeColor = Color.Silver,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(24, 0, 0, 0)
            };

            var settings = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 62,
                BackColor = Color.FromArgb(26, 26, 32)
            };
            _autoConnect = new CheckBox
            {
                Text = "Connect automatically on launch",
                Location = new Point(24, 6),
                Size = new Size(290, 22),
                ForeColor = Color.Gainsboro
            };
            _autoConnect.CheckedChanged += (_, __) =>
            {
                StateService.Current.AutoConnect = _autoConnect.Checked;
                StateService.SaveAsync();
            };
            settings.Controls.Add(_autoConnect);

            _autoStart = new CheckBox
            {
                Text = "Start with Windows",
                Location = new Point(322, 6),
                Size = new Size(180, 22),
                ForeColor = Color.Gainsboro
            };
            _autoStart.CheckedChanged += (_, __) => AutoStart.SetEnabled(_autoStart.Checked);
            settings.Controls.Add(_autoStart);

            _startMinimized = new CheckBox
            {
                Text = "Start minimized to tray",
                Location = new Point(510, 6),
                Size = new Size(200, 22),
                ForeColor = Color.Gainsboro
            };
            _startMinimized.CheckedChanged += (_, __) =>
            {
                StateService.Current.StartMinimized = _startMinimized.Checked;
                StateService.SaveAsync();

                // Rewrite the Run entry so it gains/loses the --minimized flag.
                if (AutoStart.IsEnabled()) AutoStart.SetEnabled(true);
            };
            settings.Controls.Add(_startMinimized);

            settings.Controls.Add(new Label
            {
                Text = "Applies to the Windows startup entry.",
                ForeColor = Color.FromArgb(100, 100, 110),
                Location = new Point(718, 10),
                Size = new Size(250, 18)
            });

            var stateLink = new LinkLabel
            {
                Text = "Open state folder",
                Location = new Point(24, 34),
                Size = new Size(150, 22),
                LinkColor = Color.FromArgb(120, 170, 240),
                ActiveLinkColor = Color.White
            };
            stateLink.LinkClicked += (_, __) =>
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(StateService.StatePath)!);
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{Path.GetDirectoryName(StateService.StatePath)}\"",
                        UseShellExecute = true
                    });
                }
                catch { /* ignore */ }
            };
            settings.Controls.Add(stateLink);

            var forgetLink = new LinkLabel
            {
                Text = "Forget light",
                Location = new Point(182, 34),
                Size = new Size(96, 22),
                LinkColor = Color.FromArgb(200, 130, 120),
                ActiveLinkColor = Color.White
            };
            forgetLink.LinkClicked += (_, __) =>
            {
                StateService.Current.DeviceId = null;
                StateService.Current.DeviceName = null;
                StateService.Current.DeviceAddress = null;
                StateService.SaveAsync();
                _addressBox.Clear();
                _status.Text = "Saved light forgotten. Scan to connect a new one.";
                _status.ForeColor = Color.Silver;
            };
            settings.Controls.Add(forgetLink);

            Controls.Add(_devices);
            Controls.Add(logPanel);
            Controls.Add(_status);
            Controls.Add(settings);
            Controls.Add(toolbar);
            Controls.Add(header);
        }

        private static Button MakeButton(string text, int x, int y, int width)
        {
            var button = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(width, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            return button;
        }

        // -------------------------------------------------------------- ble glue

        private void HookBle()
        {
            _ble.Log += OnBleLog;
            _ble.ConnectionChanged += OnConnectionChanged;
        }

        private void OnBleLog(string message)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(new Action(SyncLogFromHistory));
        }

        /// <summary>
        /// Replays log lines the service buffered before this panel had a handle,
        /// then appends anything new. Also refreshes the connection line.
        /// </summary>
        private void SyncFromService()
        {
            SyncLogFromHistory();
            UpdateConnectionStatus();
        }

        private void SyncLogFromHistory()
        {
            var history = _ble.LogHistory;

            // The service trims old lines; restart if we fall behind its window.
            if (_logCursor > history.Count)
            {
                _log.Items.Clear();
                _logCursor = 0;
            }

            for (int i = _logCursor; i < history.Count; i++)
                AppendLog(history[i]);

            _logCursor = history.Count;
        }

        private void UpdateConnectionStatus()
        {
            if (_ble.IsConnected)
            {
                string name = string.IsNullOrWhiteSpace(_ble.ConnectedName) ? "light" : _ble.ConnectedName;
                _status.Text = $"Connected to {name}.";
                _status.ForeColor = Color.FromArgb(110, 220, 140);
            }
            else if (_status.Text == "Not connected." || _status.Text.StartsWith("Connected to ", StringComparison.Ordinal))
            {
                _status.Text = "Not connected.";
                _status.ForeColor = Color.Silver;
            }

            UpdateButtons();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) SyncFromService();
        }

        private void AppendLog(string message)
        {
            _log.Items.Add(message);
            while (_log.Items.Count > 400) _log.Items.RemoveAt(0);
            _log.TopIndex = Math.Max(0, _log.Items.Count - 1);
        }

        private void OnConnectionChanged(bool connected, string name)
        {
            if (IsDisposed) return;
            if (!IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                _status.Text = connected ? $"Connected to {name}." : "Not connected.";
                _status.ForeColor = connected ? Color.FromArgb(110, 220, 140) : Color.Silver;
                UpdateButtons();
            }));
        }

        // --------------------------------------------------------------- scanning

        private void StartScan()
        {
            _items.Clear();
            _devices.Items.Clear();
            _scanning = true;
            _scanCompleted = false;
            _status.Text = "Scanning live advertisements…";
            _status.ForeColor = Color.Silver;
            UpdateButtons();

            _ = _ble.LogRadioAsync();
            _ble.StartScan(OnDeviceFound, OnScanCompleted);
        }

        private void StopScan()
        {
            _ble.StopScan();
            _scanning = false;
            _status.Text = $"Scan stopped — {_devices.Items.Count} device(s) found.";
            UpdateButtons();
        }

        private void OnDeviceFound(BleDeviceInfo info)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(new Action(() => AddOrUpdateDevice(info)));
        }

        private void OnScanCompleted()
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                if (_scanCompleted) return;
                _scanCompleted = true;
                _scanning = false;
                _status.Text = $"Scan complete — {_devices.Items.Count} device(s) found.";
                UpdateButtons();
            }));
        }

        private void AddOrUpdateDevice(BleDeviceInfo info)
        {
            string key = string.IsNullOrEmpty(info.Address) ? info.Id : info.Address;

            if (_items.TryGetValue(key, out var existing))
            {
                // A scan response can supply the name after the first sighting.
                existing.Text = info.Name;
                existing.SubItems[1].Text = FormatSignal(info.Rssi);
                existing.SubItems[2].Text = string.IsNullOrEmpty(info.Address) ? "-" : info.Address;
                existing.SubItems[3].Text = info.Source;
                existing.Tag = info;
                return;
            }

            var item = new ListViewItem(info.Name)
            {
                Tag = info
            };
            item.SubItems.Add(FormatSignal(info.Rssi));
            item.SubItems.Add(string.IsNullOrEmpty(info.Address) ? "-" : info.Address);
            item.SubItems.Add(info.Source);

            _items[key] = item;

            // Keep filtered-out devices cached so unticking the filter reveals them.
            if (!_lightOnly.Checked || LooksLikeLight(info.Name))
                _devices.Items.Add(item);
        }

        private void RebuildList()
        {
            _devices.Items.Clear();
            foreach (var item in _items.Values)
            {
                if (_lightOnly.Checked && item.Tag is BleDeviceInfo info && !LooksLikeLight(info.Name))
                    continue;
                _devices.Items.Add(item);
            }
        }

        private static string FormatSignal(short rssi) => rssi == 0 ? "-" : $"{rssi} dBm";

        private static bool LooksLikeLight(string name)
        {
            foreach (var hint in LightNameHints)
                if (name.Contains(hint, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _ble.Log -= OnBleLog;
                _ble.ConnectionChanged -= OnConnectionChanged;
            }
            base.Dispose(disposing);
        }

        // -------------------------------------------------------------- connect

        private async Task ConnectSelectedAsync()
        {
            if (_devices.SelectedItems.Count == 0)
            {
                _status.Text = "Select a device in the list first.";
                return;
            }

            if (_devices.SelectedItems[0].Tag is not BleDeviceInfo info) return;

            // A live advertisement scan never ends on its own; stop it before
            // connecting so the radio is not left scanning during the GATT setup.
            if (_scanning) StopScan();

            SetBusy(true);
            _status.Text = $"Connecting to {info.Name}…";
            _status.ForeColor = Color.Silver;

            bool ok;
            if (!string.IsNullOrEmpty(info.Id))
            {
                // Device came from a Windows device record.
                ok = await _ble.ConnectAsync(info.Id);
            }
            else if (BleService.TryParseBluetoothAddress(info.Address, out ulong address, out _))
            {
                // Live advertisement: connect straight to the MAC we heard.
                ok = await _ble.ConnectByAddressAsync(address);
            }
            else
            {
                SetBusy(false);
                _status.Text = "This advertisement has no usable address.";
                _status.ForeColor = Color.FromArgb(230, 140, 120);
                return;
            }

            SetBusy(false);
            if (ok)
            {
                var state = StateService.Current;
                state.DeviceId = info.Id;
                state.DeviceName = info.Name;
                state.DeviceAddress = BleService.TryParseBluetoothAddress(info.Address, out _, out string normalized)
                    ? normalized
                    : null;
                StateService.SaveAsync();
                _status.Text = $"Connected to {info.Name}.";
                _status.ForeColor = Color.FromArgb(110, 220, 140);
            }
            else
            {
                _status.Text = "Connection failed. Check the log for details.";
                _status.ForeColor = Color.FromArgb(230, 140, 120);
            }
        }

        /// <summary>
        /// Connects to a pasted MAC address with
        /// <see cref="Windows.Devices.Bluetooth.BluetoothLEDevice.FromBluetoothAddressAsync(ulong)"/>,
        /// so no advertisement scan is required.
        /// </summary>
        private async Task ConnectAddressAsync()
        {
            if (!BleService.TryParseBluetoothAddress(_addressBox.Text, out ulong address, out string normalized))
            {
                _status.Text = "Enter a MAC address like FF:FF:10:F7:49:75.";
                _status.ForeColor = Color.FromArgb(230, 140, 120);
                _addressBox.Focus();
                _addressBox.SelectAll();
                return;
            }

            if (_scanning) StopScan();

            _addressBox.Text = normalized;
            SetBusy(true);
            _status.Text = $"Connecting to {normalized}…";
            _status.ForeColor = Color.Silver;

            bool ok = await _ble.ConnectByAddressAsync(address);

            SetBusy(false);
            if (ok)
            {
                var state = StateService.Current;
                state.DeviceAddress = normalized;
                state.DeviceId = _ble.ConnectedId;
                state.DeviceName = _ble.ConnectedName;
                StateService.SaveAsync();

                string name = string.IsNullOrWhiteSpace(_ble.ConnectedName) ? "light" : _ble.ConnectedName;
                _status.Text = $"Connected to {name} ({normalized}).";
                _status.ForeColor = Color.FromArgb(110, 220, 140);
            }
            else
            {
                _status.Text = "Direct connection failed. Check the log for details.";
                _status.ForeColor = Color.FromArgb(230, 140, 120);
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _devices.Enabled = !busy;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            bool connected = _ble.IsConnected;
            _scanButton.Enabled = !_busy && !_scanning;
            _stopButton.Enabled = !_busy && _scanning;
            // Connecting is allowed while scanning: a live watcher runs until
            // the user stops it, and ConnectSelectedAsync stops it first.
            _connectButton.Enabled = !_busy && _devices.SelectedItems.Count > 0;
            _disconnectButton.Enabled = !_busy && connected;
            _addressBox.Enabled = !_busy;
            _connectAddressButton.Enabled = !_busy;
        }
    }
}
