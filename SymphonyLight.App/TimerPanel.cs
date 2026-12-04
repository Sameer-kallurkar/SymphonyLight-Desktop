using System;
using System.Drawing;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    public sealed class TimerPanel : UserControl
    {
        private readonly BleService _ble;

        private CheckBox _onEnabled = null!;
        private NumericUpDown _onHour = null!;
        private NumericUpDown _onMinute = null!;
        private CheckBox[] _onDays = null!;

        private CheckBox _offEnabled = null!;
        private NumericUpDown _offHour = null!;
        private NumericUpDown _offMinute = null!;
        private CheckBox[] _offDays = null!;

        private Label _status = null!;

        private readonly System.Windows.Forms.Timer _queryTimeout = new() { Interval = 2500 };
        private bool _awaitingQuery;
        private bool _sawOnReply;
        private bool _sawOffReply;

        private static readonly string[] DayLabels = { "M", "T", "W", "TH", "F", "SA", "SU" };

        public TimerPanel(BleService ble)
        {
            _ble = ble;
            Dock = DockStyle.Fill;
            BackColor = Color.FromArgb(30, 30, 36);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9.5f);

            BuildUi();
            SyncFromState();

            _ble.NotificationReceived += OnNotification;
            _queryTimeout.Tick += OnQueryTimeout;
        }

        private void BuildUi()
        {
            Controls.Add(new Label
            {
                Text = "Schedule",
                Font = new Font("Segoe UI Semibold", 15f),
                ForeColor = Color.White,
                Location = new Point(24, 16),
                Size = new Size(300, 32)
            });

            Controls.Add(new Label
            {
                Text = "The schedule is stored on the light itself, so it keeps working while this app is closed.",
                ForeColor = Color.Gray,
                Location = new Point(26, 50),
                Size = new Size(680, 20)
            });

            var onGroup = BuildGroup(
                "Turn on schedule", 24,
                out _onEnabled, out _onHour, out _onMinute, out _onDays);
            var applyOn = new Button
            {
                Text = "Apply on-schedule",
                Location = new Point(16, 160),
                Size = new Size(160, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White
            };
            applyOn.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            applyOn.Click += (_, __) => ApplySchedule(isOn: true);
            onGroup.Controls.Add(applyOn);
            Controls.Add(onGroup);

            var offGroup = BuildGroup(
                "Turn off schedule", 410,
                out _offEnabled, out _offHour, out _offMinute, out _offDays);

            var applyOff = new Button
            {
                Text = "Apply off-schedule",
                Location = new Point(16, 160),
                Size = new Size(160, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White
            };
            applyOff.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            applyOff.Click += (_, __) => ApplySchedule(isOn: false);
            offGroup.Controls.Add(applyOff);
            Controls.Add(offGroup);

            var query = new Button
            {
                Text = "Query schedule",
                Location = new Point(24, 330),
                Size = new Size(150, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White
            };
            query.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);
            query.Click += (_, __) => QueryDevice();
            Controls.Add(query);

            _status = new Label
            {
                Text = "",
                ForeColor = Color.Gray,
                Location = new Point(206, 330),
                Size = new Size(560, 40)
            };
            Controls.Add(_status);
        }

        private GroupBox BuildGroup(
            string title, int x,
            out CheckBox enabled,
            out NumericUpDown hour,
            out NumericUpDown minute,
            out CheckBox[] days)
        {
            var group = new GroupBox
            {
                Text = title,
                Location = new Point(x, 84),
                Size = new Size(366, 210),
                ForeColor = Color.Gainsboro
            };

            enabled = new CheckBox
            {
                Text = "Enabled",
                Location = new Point(16, 26),
                Size = new Size(110, 24),
                ForeColor = Color.Gainsboro
            };
            group.Controls.Add(enabled);

            group.Controls.Add(new Label
            {
                Text = "Time",
                ForeColor = Color.Gray,
                Location = new Point(16, 62),
                Size = new Size(40, 20)
            });

            hour = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 23,
                Value = 18,
                Location = new Point(62, 60),
                Width = 56,
                BackColor = Color.FromArgb(45, 45, 52),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            minute = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 59,
                Value = 0,
                Location = new Point(130, 60),
                Width = 56,
                BackColor = Color.FromArgb(45, 45, 52),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            group.Controls.Add(hour);
            group.Controls.Add(new Label
            {
                Text = ":",
                ForeColor = Color.Gainsboro,
                Location = new Point(120, 62),
                Size = new Size(10, 20)
            });
            group.Controls.Add(minute);

            group.Controls.Add(new Label
            {
                Text = "Days",
                ForeColor = Color.Gray,
                Location = new Point(16, 98),
                Size = new Size(50, 20)
            });

            days = new CheckBox[7];
            for (int i = 0; i < 7; i++)
            {
                days[i] = new CheckBox
                {
                    Text = DayLabels[i],
                    Location = new Point(62 + i * 42, 96),
                    Size = new Size(40, 24),
                    ForeColor = Color.Gainsboro,
                    Checked = true
                };
                group.Controls.Add(days[i]);
            }

            return group;
        }

        // --------------------------------------------------------------- logic

        private void QueryDevice()
        {
            if (!_ble.IsConnected)
            {
                _status.ForeColor = Color.FromArgb(210, 170, 110);
                _status.Text = "Connect to the light first, then query again.";
                return;
            }

            _awaitingQuery = true;
            _sawOnReply = false;
            _sawOffReply = false;
            _status.ForeColor = Color.Gray;
            _status.Text = "Asking the light for its stored schedule…";

            _queryTimeout.Stop();
            _queryTimeout.Start();
            _ = _ble.SendAsync(Frame.QueryTimer());
        }

        private void OnQueryTimeout(object? sender, EventArgs e)
        {
            _queryTimeout.Stop();
            if (!_awaitingQuery) return;

            _awaitingQuery = false;
            _status.ForeColor = Color.Gray;
            _status.Text = _sawOnReply || _sawOffReply
                ? "Read the schedule from the light."
                : "No reply from the light. It may be out of range, or no schedule has been set.";
        }

        /// <summary>
        /// Reply frame from the light for a timer query (cmd 0x0D, sub 6):
        /// BC 0D 06 01 &lt;onOff&gt; &lt;enabled&gt; &lt;weekMask&gt; &lt;hour&gt; &lt;min&gt; 55.
        /// The light answers once per schedule (on and off).
        /// </summary>
        private void OnNotification(byte[] data)
        {
            if (!TimerReply.TryParse(data, out var reply)) return;

            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(() => ApplyDeviceSchedule(reply)));
                }
                catch (InvalidOperationException)
                {
                    // Handle was destroyed between the check and the marshal.
                }
                return;
            }

            ApplyDeviceSchedule(reply);
        }

        private void ApplyDeviceSchedule(TimerSchedule reply)
        {
            if (IsDisposed) return;

            var state = StateService.Current;

            if (reply.IsOn)
            {
                _onEnabled.Checked = reply.Enabled;
                _onHour.Value = reply.Hour;
                _onMinute.Value = reply.Minute;
                ApplyMask(_onDays, reply.WeekMask);

                state.TimerOnEnabled = reply.Enabled;
                state.TimerOnHour = reply.Hour;
                state.TimerOnMinute = reply.Minute;
                state.TimerOnDays = reply.WeekMask;
                _sawOnReply = true;
            }
            else
            {
                _offEnabled.Checked = reply.Enabled;
                _offHour.Value = reply.Hour;
                _offMinute.Value = reply.Minute;
                ApplyMask(_offDays, reply.WeekMask);

                state.TimerOffEnabled = reply.Enabled;
                state.TimerOffHour = reply.Hour;
                state.TimerOffMinute = reply.Minute;
                state.TimerOffDays = reply.WeekMask;
                _sawOffReply = true;
            }

            StateService.SaveAsync();

            if (_sawOnReply && _sawOffReply)
            {
                _awaitingQuery = false;
                _queryTimeout.Stop();
            }

            _status.ForeColor = Color.Gray;
            _status.Text =
                $"From light — on {state.TimerOnHour:00}:{state.TimerOnMinute:00} " +
                $"{(state.TimerOnEnabled ? "enabled" : "disabled")}, " +
                $"off {state.TimerOffHour:00}:{state.TimerOffMinute:00} " +
                $"{(state.TimerOffEnabled ? "enabled" : "disabled")}.";
        }

        private void ApplySchedule(bool isOn)
        {
            byte mask = BuildMask(isOn ? _onDays : _offDays);
            var state = StateService.Current;

            if (isOn)
            {
                state.TimerOnEnabled = _onEnabled.Checked;
                state.TimerOnHour = (int)_onHour.Value;
                state.TimerOnMinute = (int)_onMinute.Value;
                state.TimerOnDays = mask;
            }
            else
            {
                state.TimerOffEnabled = _offEnabled.Checked;
                state.TimerOffHour = (int)_offHour.Value;
                state.TimerOffMinute = (int)_offMinute.Value;
                state.TimerOffDays = mask;
            }
            StateService.SaveAsync();

            _ = _ble.SendAsync(Frame.SetTimer(
                isOn ? (byte)1 : (byte)0,
                (isOn ? _onEnabled : _offEnabled).Checked ? (byte)1 : (byte)0,
                mask,
                (byte)(isOn ? _onHour.Value : _offHour.Value),
                (byte)(isOn ? _onMinute.Value : _offMinute.Value)));

            _status.ForeColor = Color.Gray;
            _status.Text = _ble.IsConnected
                ? (isOn ? "On" : "Off") + " schedule sent to the light."
                : "Saved. It will be sent when the light connects.";
        }

        private static byte BuildMask(CheckBox[] days)
        {
            byte mask = 0;
            for (int i = 0; i < days.Length; i++)
                if (days[i].Checked) mask |= (byte)(1 << i);
            return mask;
        }

        private static void ApplyMask(CheckBox[] days, int mask)
        {
            for (int i = 0; i < days.Length; i++)
                days[i].Checked = (mask & (1 << i)) != 0;
        }

        public void SyncFromState()
        {
            var state = StateService.Current;

            _onEnabled.Checked = state.TimerOnEnabled;
            _onHour.Value = Math.Clamp(state.TimerOnHour, 0, 23);
            _onMinute.Value = Math.Clamp(state.TimerOnMinute, 0, 59);
            ApplyMask(_onDays, state.TimerOnDays);

            _offEnabled.Checked = state.TimerOffEnabled;
            _offHour.Value = Math.Clamp(state.TimerOffHour, 0, 23);
            _offMinute.Value = Math.Clamp(state.TimerOffMinute, 0, 59);
            ApplyMask(_offDays, state.TimerOffDays);
        }

        public void SendSavedSchedule()
        {
            var state = StateService.Current;
            _ = _ble.SendAsync(Frame.SetTimer(1,
                state.TimerOnEnabled ? (byte)1 : (byte)0,
                (byte)state.TimerOnDays,
                (byte)Math.Clamp(state.TimerOnHour, 0, 23),
                (byte)Math.Clamp(state.TimerOnMinute, 0, 59)));

            _ = _ble.SendAsync(Frame.SetTimer(0,
                state.TimerOffEnabled ? (byte)1 : (byte)0,
                (byte)state.TimerOffDays,
                (byte)Math.Clamp(state.TimerOffHour, 0, 23),
                (byte)Math.Clamp(state.TimerOffMinute, 0, 59)));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _ble.NotificationReceived -= OnNotification;
                _queryTimeout.Tick -= OnQueryTimeout;
                _queryTimeout.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
