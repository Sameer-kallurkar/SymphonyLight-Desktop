using System;
using System.Drawing;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    public sealed class MicPanel : UserControl
    {
        private readonly BleService _ble;
        private readonly ReactiveController _reactive;

        private RadioButton _rbDeviceMic = null!;
        private RadioButton _rbPcMic = null!;
        private RadioButton[] _modeRadios = null!;
        private Button _startStop = null!;
        private DarkSlider _sensitivity = null!;
        private Label _sensitivityValue = null!;
        private LevelMeter _meter = null!;
        private Label _hzLabel = null!;
        private Label _status = null!;
        private ThemeSelector _theme = null!;

        private bool _syncing;

        public MicPanel(BleService ble, ReactiveController reactive)
        {
            _ble = ble;
            _reactive = reactive;
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(30, 30, 36);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9.5f);

            BuildUi();
            HookReactive();
            SyncFromState();
        }

        private void BuildUi()
        {
            Controls.Add(new Label
            {
                Text = "Microphone",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = Color.White,
                Location = new Point(24, 16),
                Size = new Size(300, 32)
            });

            Controls.Add(new Label
            {
                Text = "Let the light react to sound. Use the light's own microphone or capture this PC's mic.",
                ForeColor = Color.Gray,
                Location = new Point(26, 50),
                Size = new Size(640, 20)
            });

            // ---- source -----------------------------------------------------
            var sourceGroup = new GroupBox
            {
                Text = "Reactive source",
                Location = new Point(24, 84),
                Size = new Size(430, 100),
                ForeColor = Color.Gainsboro
            };

            _rbDeviceMic = new RadioButton
            {
                Text = "Light's built-in microphone (device reacts by itself)",
                Location = new Point(14, 26),
                Size = new Size(400, 24),
                ForeColor = Color.Gainsboro
            };
            _rbDeviceMic.CheckedChanged += (_, __) => { if (_rbDeviceMic.Checked) SelectSource(0); };

            _rbPcMic = new RadioButton
            {
                Text = "This PC's microphone (app analyses audio)",
                Location = new Point(14, 56),
                Size = new Size(400, 24),
                ForeColor = Color.Gainsboro
            };
            _rbPcMic.CheckedChanged += (_, __) => { if (_rbPcMic.Checked) SelectSource(1); };

            sourceGroup.Controls.Add(_rbDeviceMic);
            sourceGroup.Controls.Add(_rbPcMic);
            Controls.Add(sourceGroup);

            // ---- device effect ---------------------------------------------
            var modeGroup = new GroupBox
            {
                Text = "Device microphone effect",
                Location = new Point(24, 196),
                Size = new Size(430, 168),
                ForeColor = Color.Gainsboro
            };

            var modes = new[] { "Energy", "Rhythm", "Spectrum", "Scroll" };
            _modeRadios = new RadioButton[modes.Length];
            for (int i = 0; i < modes.Length; i++)
            {
                var radio = new RadioButton
                {
                    Text = modes[i],
                    Location = new Point(14, 26 + i * 32),
                    Size = new Size(200, 24),
                    ForeColor = Color.Gainsboro,
                    Tag = i + 1
                };
                radio.CheckedChanged += (_, __) =>
                {
                    if (_syncing || !radio.Checked || radio.Tag is not int mode) return;
                    StateService.Current.MicMode = mode;
                    StateService.SaveAsync();
                    PowerState.EnsureOn(_ble);
                    _ = _ble.SendAsync(Frame.MicMode((byte)mode));
                };
                _modeRadios[i] = radio;
                modeGroup.Controls.Add(radio);
            }
            Controls.Add(modeGroup);

            // ---- local capture ---------------------------------------------
            int x = 486;

            Controls.Add(new Label
            {
                Text = "PC microphone reactive",
                ForeColor = Color.Gray,
                Location = new Point(x, 84),
                Size = new Size(220, 18)
            });

            _startStop = new Button
            {
                Location = new Point(x, 106),
                Size = new Size(230, 42),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(45, 110, 70),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Text = "Start PC mic reactive"
            };
            _startStop.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            _startStop.Click += (_, __) => ToggleReactive();
            Controls.Add(_startStop);

            Controls.Add(new Label
            {
                Text = "Sensitivity",
                ForeColor = Color.Gray,
                Location = new Point(x, 162),
                Size = new Size(120, 18)
            });

            _sensitivityValue = new Label
            {
                Text = "50",
                ForeColor = Color.White,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(x + 170, 160),
                Size = new Size(60, 20)
            };
            Controls.Add(_sensitivityValue);

            _sensitivity = new DarkSlider
            {
                Minimum = 0,
                Maximum = 100,
                Location = new Point(x, 184),
                Size = new Size(244, 28)
            };
            _sensitivity.ValueChanged += (_, __) =>
            {
                int value = _sensitivity.Value;
                _sensitivityValue.Text = value.ToString();
                if (_syncing) return;

                StateService.Current.MicSensitivity = value;
                StateService.SaveAsync();
                _reactive.Sensitivity = 0.5f + value * 0.045f;
                _ = _ble.SendAsync(Frame.MicSensitivity((byte)value));
            };
            Controls.Add(_sensitivity);

            Controls.Add(new Label
            {
                Text = "Input level",
                ForeColor = Color.Gray,
                Location = new Point(x, 236),
                Size = new Size(120, 18)
            });

            _meter = new LevelMeter
            {
                Location = new Point(x, 258),
                Size = new Size(230, 16)
            };
            Controls.Add(_meter);

            _hzLabel = new Label
            {
                Text = "—",
                ForeColor = Color.Gainsboro,
                Location = new Point(x, 282),
                Size = new Size(230, 20),
                Font = new Font("Consolas", 9f)
            };
            Controls.Add(_hzLabel);

            _status = new Label
            {
                Text = "Stopped",
                ForeColor = Color.Gray,
                Location = new Point(x, 308),
                Size = new Size(230, 40)
            };
            Controls.Add(_status);

            // ---- reactive colour -------------------------------------------
            _theme = new ThemeSelector(_reactive, forMusic: false)
            {
                Location = new Point(24, 376)
            };
            _theme.Changed += ApplyTheme;
            Controls.Add(_theme);
        }

        private void ApplyTheme()
        {
            _theme.ApplyTo(_reactive);
        }

        // --------------------------------------------------------------- logic

        private void HookReactive()
        {
            _reactive.FrameReady += OnFrame;
            _reactive.StatusChanged += OnStatusChanged;
        }

        private void OnFrame(AudioFrame frame)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                _meter.Level = frame.Level;
                _hzLabel.Text = $"{frame.PeakHz,5:0} Hz   hue {frame.Hue,3}°   level {frame.Level:P0}";
            }));
        }

        private void OnStatusChanged(string status)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                _status.Text = status;
                UpdateStartButton();
            }));
        }

        private void SelectSource(int source)
        {
            if (_syncing) return;

            StateService.Current.MicSource = source;
            StateService.SaveAsync();

            if (source == 0)
            {
                // The light listens with its own microphone. 0x0F takes
                // 1 = device microphone, 0 = app/phone microphone.
                if (_reactive.IsRunning && !_reactive.IsLoopback) _reactive.Stop();
                PowerState.EnsureOn(_ble);
                _ = _ble.SendAsync(Frame.MicSource(1));
                _ = _ble.SendAsync(Frame.MicOnOff(1));
                _status.Text = "Using the light's built-in microphone.";
            }
            else
            {
                _ = _ble.SendAsync(Frame.MicOnOff(0));
                _ = _ble.SendAsync(Frame.MicSource(0));
                _status.Text = "Ready to stream this PC's microphone.";
            }

            UpdateStartButton();
        }

        private void ToggleReactive()
        {
            if (_reactive.IsRunning && !_reactive.IsLoopback)
            {
                _reactive.Stop();
                _meter.Level = 0;
                _hzLabel.Text = "—";
                UpdateStartButton();
                return;
            }

            if (!_rbPcMic.Checked)
            {
                _rbPcMic.Checked = true;   // switches source, stops device mic
            }

            ApplyTheme();
            _reactive.Sensitivity =
                0.5f + Math.Clamp(StateService.Current.MicSensitivity, 0, 100) * 0.045f;

            if (_reactive.Start(loopback: false, out string error))
            {
                PowerState.EnsureOn(_ble);
                _status.Text = "Capturing this PC's microphone.";
            }
            else
            {
                _status.Text = "Could not start microphone capture.";
                MessageBox.Show(this,
                    "Could not start microphone capture:\n\n" + error,
                    "Microphone", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            UpdateStartButton();
        }

        private void UpdateStartButton()
        {
            bool runningMic = _reactive.IsRunning && !_reactive.IsLoopback;
            _startStop.Text = runningMic ? "Stop PC mic reactive" : "Start PC mic reactive";
            _startStop.BackColor = runningMic
                ? Color.FromArgb(130, 55, 55)
                : Color.FromArgb(45, 110, 70);
        }

        public void SyncFromState()
        {
            var state = StateService.Current;
            _syncing = true;

            if (state.MicSource == 0) _rbDeviceMic.Checked = true;
            else _rbPcMic.Checked = true;

            int mode = Math.Clamp(state.MicMode, 1, 4);
            _modeRadios[mode - 1].Checked = true;

            int sensitivity = Math.Clamp(state.MicSensitivity, 0, 100);
            _sensitivity.Value = sensitivity;
            _sensitivityValue.Text = sensitivity.ToString();
            _reactive.Sensitivity = 0.5f + sensitivity * 0.045f;

            _syncing = false;
            _theme.SyncFromState();
            UpdateStartButton();
        }
    }
}
