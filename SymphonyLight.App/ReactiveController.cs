using System;
using System.Collections.Generic;
using System.Drawing;

namespace SymphonyLight.App
{
    /// <summary>
    /// Bridges the audio analyser to the BLE link: throttles outgoing colour
    /// frames and only sends when the colour actually changes. The caller can
    /// choose rainbow, the current static colour, or a 2–3 colour palette.
    /// </summary>
    public sealed class ReactiveController : IDisposable
    {
        private readonly BleService _ble;
        private readonly ReactiveEngine _engine = new();
        private DateTime _lastSend = DateTime.MinValue;
        private int _lastHue = -1;
        private int _lastSaturation = -1;

        /// <summary>Raised on the audio thread for every analysed frame.</summary>
        public event Action<AudioFrame>? FrameReady;
        public event Action<string>? StatusChanged;

        public ReactiveController(BleService ble)
        {
            _ble = ble;
            _engine.FrameReady += OnFrame;
            _engine.StatusChanged += s => StatusChanged?.Invoke(s);
        }

        public bool IsRunning => _engine.IsRunning;

        /// <summary>True when the active capture is system output, false for microphone.</summary>
        public bool IsLoopback { get; private set; }

        public ReactiveColourSource ColourSource { get; private set; } = ReactiveColourSource.Rainbow;

        public IReadOnlyList<Color> Palette { get; private set; } = Array.Empty<Color>();

        /// <summary>Gain applied to the detected loudness (0.2 .. 5).</summary>
        public float Sensitivity
        {
            get => _engine.Sensitivity;
            set => _engine.Sensitivity = Math.Clamp(value, 0.2f, 5f);
        }

        /// <summary>
        /// Selects the reactive palette. <paramref name="palette"/> is only used
        /// when <paramref name="source"/> is <see cref="ReactiveColourSource.Theme"/>.
        /// </summary>
        public void Configure(ReactiveColourSource source, IReadOnlyList<Color>? palette)
        {
            ColourSource = source;
            Palette = source == ReactiveColourSource.Theme && palette != null
                ? palette
                : Array.Empty<Color>();
            ResetThrottle();
        }

        public bool Start(bool loopback, out string error)
        {
            ResetThrottle();
            bool started = _engine.Start(loopback, out error);
            if (started) IsLoopback = loopback;
            return started;
        }

        public void Stop() => _engine.Stop();

        private void ResetThrottle()
        {
            _lastHue = -1;
            _lastSaturation = -1;
            _lastSend = DateTime.MinValue;
        }

        private void OnFrame(AudioFrame frame)
        {
            FrameReady?.Invoke(frame);

            if (!_ble.IsConnected) return;

            var now = DateTime.UtcNow;
            if ((now - _lastSend).TotalMilliseconds < 40) return;

            var (hue, saturation) = ResolveColour(frame);

            bool changed = Math.Abs(hue - _lastHue) >= 2 ||
                           Math.Abs(saturation - _lastSaturation) >= 25;
            if (!changed) return;

            _lastSend = now;
            _lastHue = hue;
            _lastSaturation = saturation;

            // The stock app streams microphone colours with 0x09 and music
            // colours with the plain HSV frame (0x04).
            _ble.TrySend(IsLoopback
                ? Frame.HsvColor(hue, saturation)
                : Frame.MicReactive(hue, saturation));
        }

        private (int hue, int sat) ResolveColour(AudioFrame frame)
        {
            switch (ColourSource)
            {
                case ReactiveColourSource.CurrentColour:
                {
                    var state = StateService.Current;
                    int hue = state.ColorMode == 1
                        ? WarmColdRing.ColourForAngle(state.WarmColdAngle).hue
                        : state.Hue;
                    return (hue, 150 + (int)Math.Round(850 * frame.Level));
                }

                case ReactiveColourSource.Theme:
                    return ThemePalette.ColourAt(Palette, frame.Level);

                default:
                    return (frame.Hue, frame.Saturation);
            }
        }

        public void Dispose()
        {
            _engine.FrameReady -= OnFrame;
            _engine.Dispose();
        }
    }
}
