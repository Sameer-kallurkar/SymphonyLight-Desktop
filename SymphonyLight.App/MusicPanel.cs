using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using NAudio.Wave;

namespace SymphonyLight.App
{
    public sealed class MusicPanel : UserControl
    {
        private readonly BleService _ble;
        private readonly ReactiveController _reactive;

        private Button _startStop = null!;
        private Button _playFile = null!;
        private Label _fileLabel = null!;
        private DarkSlider _sensitivity = null!;
        private Label _sensitivityValue = null!;
        private LevelMeter _meter = null!;
        private Label _hzLabel = null!;
        private Label _status = null!;
        private ThemeSelector _theme = null!;

        private WaveStream? _reader;
        private WaveOutEvent? _output;
        private bool _syncing;

        public MusicPanel(BleService ble, ReactiveController reactive)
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
                Text = "Music",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = Color.White,
                Location = new Point(24, 16),
                Size = new Size(300, 32)
            });

            Controls.Add(new Label
            {
                Text = "React to anything playing on this PC. Audio is captured with WASAPI loopback and analysed with an FFT.",
                ForeColor = Color.Gray,
                Location = new Point(26, 50),
                Size = new Size(740, 40),
                AutoSize = false
            });

            // ---- system audio ---------------------------------------------
            var systemGroup = new GroupBox
            {
                Text = "System audio",
                Location = new Point(24, 84),
                Size = new Size(430, 132),
                ForeColor = Color.Gainsboro
            };

            _startStop = new Button
            {
                Location = new Point(16, 28),
                Size = new Size(250, 42),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(45, 110, 70),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Text = "Start system audio reactive"
            };
            _startStop.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            _startStop.Click += (_, __) => ToggleReactive();
            systemGroup.Controls.Add(_startStop);

            systemGroup.Controls.Add(new Label
            {
                Text = "Works with any player — no file needed.",
                ForeColor = Color.FromArgb(120, 120, 130),
                Location = new Point(16, 86),
                Size = new Size(396, 20),
                AutoSize = false
            });
            Controls.Add(systemGroup);

            // ---- audio file ------------------------------------------------
            var fileGroup = new GroupBox
            {
                Text = "Or play an audio file",
                Location = new Point(24, 230),
                Size = new Size(430, 132),
                ForeColor = Color.Gainsboro
            };

            _playFile = new Button
            {
                Location = new Point(16, 28),
                Size = new Size(160, 36),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White,
                Text = "Play audio file…"
            };
            _playFile.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            _playFile.Click += (_, __) => ToggleFile();
            fileGroup.Controls.Add(_playFile);

            _fileLabel = new Label
            {
                Text = "No file selected",
                ForeColor = Color.Gray,
                Location = new Point(16, 76),
                Size = new Size(390, 20),
                AutoEllipsis = true
            };
            fileGroup.Controls.Add(_fileLabel);
            Controls.Add(fileGroup);

            // ---- controls ---------------------------------------------------
            int x = 486;

            Controls.Add(new Label
            {
                Text = "Sensitivity",
                ForeColor = Color.Gray,
                Location = new Point(x, 90),
                Size = new Size(120, 18)
            });

            _sensitivityValue = new Label
            {
                Text = "50",
                ForeColor = Color.White,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(x + 170, 88),
                Size = new Size(60, 20)
            };
            Controls.Add(_sensitivityValue);

            _sensitivity = new DarkSlider
            {
                Minimum = 0,
                Maximum = 100,
                Location = new Point(x, 112),
                Size = new Size(244, 28)
            };
            _sensitivity.ValueChanged += (_, __) =>
            {
                int value = _sensitivity.Value;
                _sensitivityValue.Text = value.ToString();
                if (_syncing) return;

                StateService.Current.MusicSensitivity = value;
                StateService.SaveAsync();
                _reactive.Sensitivity = 0.5f + value * 0.045f;
            };
            Controls.Add(_sensitivity);

            Controls.Add(new Label
            {
                Text = "Audio level",
                ForeColor = Color.Gray,
                Location = new Point(x, 168),
                Size = new Size(120, 18)
            });

            _meter = new LevelMeter
            {
                Location = new Point(x, 190),
                Size = new Size(230, 16)
            };
            Controls.Add(_meter);

            _hzLabel = new Label
            {
                Text = "—",
                ForeColor = Color.Gainsboro,
                Location = new Point(x, 214),
                Size = new Size(230, 20),
                Font = new Font("Consolas", 9f)
            };
            Controls.Add(_hzLabel);

            _status = new Label
            {
                Text = "Stopped",
                ForeColor = Color.Gray,
                Location = new Point(x, 240),
                Size = new Size(230, 40)
            };
            Controls.Add(_status);

            // ---- reactive colour -------------------------------------------
            _theme = new ThemeSelector(_reactive, forMusic: true)
            {
                Location = new Point(24, 376)
            };
            _theme.Changed += ApplyTheme;
            Controls.Add(_theme);

            Controls.Add(new Label
            {
                Text = "Rainbow mode follows the dominant frequency:\r\nbass → reds, mids → greens, highs → blues.",
                ForeColor = Color.FromArgb(110, 110, 120),
                Location = new Point(26, 566),
                Size = new Size(420, 44)
            });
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

        private void ToggleReactive()
        {
            if (_reactive.IsRunning && _reactive.IsLoopback)
            {
                _reactive.Stop();
                _meter.Level = 0;
                _hzLabel.Text = "—";
                UpdateStartButton();
                return;
            }

            ApplyTheme();
            _reactive.Sensitivity =
                0.5f + Math.Clamp(StateService.Current.MusicSensitivity, 0, 100) * 0.045f;

            if (_reactive.Start(loopback: true, out string error))
            {
                PowerState.EnsureOn(_ble);
                _status.Text = "Capturing system audio.";
            }
            else
            {
                _status.Text = "Could not capture system audio.";
                MessageBox.Show(this,
                    "Could not capture system audio:\n\n" + error,
                    "Music reactive", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            UpdateStartButton();
        }

        private void ToggleFile()
        {
            if (_output != null)
            {
                StopPlayback();
                return;
            }

            using var dialog = new OpenFileDialog
            {
                Filter = "Audio files|*.mp3;*.wav;*.aiff;*.m4a;*.wma;*.aac;*.flac|All files|*.*",
                Title = "Select an audio file"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                _reader = OpenReader(dialog.FileName);
                _output = new WaveOutEvent();
                _output.Init(_reader);
                _output.PlaybackStopped += OnPlaybackStopped;
                _output.Play();

                _fileLabel.Text = Path.GetFileName(dialog.FileName);
                _playFile.Text = "Stop file";

                // The file plays through the speakers, so loopback capture hears it.
                if (!_reactive.IsRunning || !_reactive.IsLoopback)
                    StartReactiveForFile();
            }
            catch (Exception ex)
            {
                StopPlayback();
                MessageBox.Show(this,
                    "Could not play this file:\n\n" + ex.Message,
                    "Music reactive", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static WaveStream OpenReader(string path)
        {
            try
            {
                return new AudioFileReader(path);
            }
            catch
            {
                return new MediaFoundationReader(path);
            }
        }

        private void StartReactiveForFile()
        {
            ApplyTheme();
            _reactive.Sensitivity =
                0.5f + Math.Clamp(StateService.Current.MusicSensitivity, 0, 100) * 0.045f;

            if (_reactive.Start(loopback: true, out string error))
            {
                PowerState.EnsureOn(_ble);
                _status.Text = "Capturing file playback.";
            }
            else
            {
                _status.Text = "Playing file, but capture failed.";
                MessageBox.Show(this,
                    "The file is playing, but system audio capture failed:\n\n" + error,
                    "Music reactive", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            UpdateStartButton();
        }

        private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                StopPlayback();
                if (e.Exception != null)
                    _status.Text = "Playback error: " + e.Exception.Message;
            }));
        }

        private void StopPlayback()
        {
            var output = _output;
            _output = null;

            if (output != null)
            {
                try { output.PlaybackStopped -= OnPlaybackStopped; } catch { }
                try { output.Stop(); } catch { }
                try { output.Dispose(); } catch { }
            }

            try { _reader?.Dispose(); } catch { }
            _reader = null;

            _playFile.Text = "Play audio file…";
            _fileLabel.Text = "No file selected";
        }

        private void UpdateStartButton()
        {
            bool runningLoopback = _reactive.IsRunning && _reactive.IsLoopback;
            _startStop.Text = runningLoopback ? "Stop system audio reactive" : "Start system audio reactive";
            _startStop.BackColor = runningLoopback
                ? Color.FromArgb(130, 55, 55)
                : Color.FromArgb(45, 110, 70);
        }

        public void SyncFromState()
        {
            var state = StateService.Current;
            _syncing = true;

            int sensitivity = Math.Clamp(state.MusicSensitivity, 0, 100);
            _sensitivity.Value = sensitivity;
            _sensitivityValue.Text = sensitivity.ToString();
            _reactive.Sensitivity = 0.5f + sensitivity * 0.045f;

            _syncing = false;
            _theme.SyncFromState();
            UpdateStartButton();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _reactive.FrameReady -= OnFrame;
                _reactive.StatusChanged -= OnStatusChanged;
                StopPlayback();
            }
            base.Dispose(disposing);
        }
    }
}
