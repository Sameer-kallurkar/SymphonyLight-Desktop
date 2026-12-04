using System;
using System.Numerics;
using NAudio.Wave;

namespace SymphonyLight.App
{
    /// <summary>One analysed slice of audio, ready to be turned into a colour.</summary>
    public sealed class AudioFrame
    {
        /// <summary>Smoothed loudness, 0..1.</summary>
        public float Level { get; init; }

        /// <summary>Dominant frequency in Hz.</summary>
        public float PeakHz { get; init; }

        /// <summary>Hue 0..359.</summary>
        public int Hue { get; init; }

        /// <summary>Saturation 0..1000.</summary>
        public int Saturation { get; init; }
    }

    /// <summary>
    /// Captures either the system output (WASAPI loopback) or the default
    /// microphone, runs a 1024-point FFT and emits a colour roughly 30x/second.
    /// </summary>
    public sealed class ReactiveEngine : IDisposable
    {
        private const int FftSize = 1024;

        private readonly object _sync = new();
        private readonly float[] _samples = new float[FftSize];
        private readonly double[] _window = new double[FftSize];
        private readonly Complex[] _fft = new Complex[FftSize];

        private IWaveIn? _capture;
        private int _count;
        private DateTime _lastEmit = DateTime.MinValue;
        private float _smoothLevel;
        private int _hue = 180;

        public event Action<AudioFrame>? FrameReady;
        public event Action<string>? StatusChanged;

        /// <summary>User gain applied to the RMS level (0.2 .. 5).</summary>
        public float Sensitivity { get; set; } = 1.0f;

        public string Status { get; private set; } = "Stopped";

        public bool IsRunning
        {
            get { lock (_sync) return _capture != null; }
        }

        public ReactiveEngine()
        {
            for (int i = 0; i < FftSize; i++)
                _window[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (FftSize - 1)));
        }

        /// <summary>Start capturing. <paramref name="loopback"/> = system audio, else microphone.</summary>
        public bool Start(bool loopback, out string error)
        {
            Stop();
            error = "";

            try
            {
                IWaveIn capture;
                if (loopback)
                {
                    capture = new WasapiLoopbackCapture();
                }
                else
                {
                    capture = new WaveInEvent
                    {
                        WaveFormat = new WaveFormat(44100, 16, 1),
                        BufferMilliseconds = 40,
                        NumberOfBuffers = 3
                    };
                }

                capture.DataAvailable += OnDataAvailable;
                capture.RecordingStopped += OnRecordingStopped;
                capture.StartRecording();

                lock (_sync)
                {
                    _capture = capture;
                    _count = 0;
                    _smoothLevel = 0f;
                }

                SetStatus(loopback ? "Capturing system audio" : "Capturing microphone");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                SetStatus("Error: " + ex.Message);
                Stop();
                return false;
            }
        }

        public void Stop()
        {
            IWaveIn? capture;
            lock (_sync)
            {
                capture = _capture;
                _capture = null;
            }

            if (capture == null) return;

            try { capture.StopRecording(); } catch { }
            try { capture.Dispose(); } catch { }

            SetStatus("Stopped");
        }

        private void SetStatus(string status)
        {
            Status = status;
            StatusChanged?.Invoke(status);
        }

        private void OnRecordingStopped(object? sender, StoppedEventArgs e)
        {
            if (e.Exception != null)
                SetStatus("Stopped: " + e.Exception.Message);

            lock (_sync)
            {
                if (ReferenceEquals(_capture, sender))
                    _capture = null;
            }
        }

        private void OnDataAvailable(object? sender, WaveInEventArgs e)
        {
            if (sender is not IWaveIn capture) return;

            var format = capture.WaveFormat;
            int channels = Math.Max(1, format.Channels);
            int bytesPerSample = Math.Max(1, format.BitsPerSample / 8);
            int frameSize = channels * bytesPerSample;
            if (frameSize <= 0) return;

            int frames = e.BytesRecorded / frameSize;
            AudioFrame? frame = null;

            for (int i = 0; i < frames; i++)
            {
                float mono = 0f;
                for (int c = 0; c < channels; c++)
                    mono += ReadSample(e.Buffer, (i * channels + c) * bytesPerSample, format);
                mono /= channels;

                lock (_sync)
                {
                    _samples[_count++] = mono;
                    if (_count >= FftSize)
                    {
                        frame = ProcessFrame(capture.WaveFormat.SampleRate);
                        _count = 0;
                    }
                }

                if (frame != null)
                {
                    FrameReady?.Invoke(frame);
                    frame = null;
                }
            }
        }

        private AudioFrame? ProcessFrame(int sampleRate)
        {
            double sumSquares = 0;
            for (int i = 0; i < FftSize; i++)
            {
                double s = _samples[i];
                sumSquares += s * s;
                _fft[i] = new Complex(s * _window[i], 0);
            }

            float rms = (float)Math.Sqrt(sumSquares / FftSize);
            Fft.Forward(_fft);

            int maxBin = Math.Min(FftSize / 2 - 1, Math.Max(2, (int)(4000f * FftSize / sampleRate)));
            int peakBin = 1;
            double peakMagnitude = 0;

            for (int i = 1; i <= maxBin; i++)
            {
                double magnitude = _fft[i].Magnitude;
                if (magnitude > peakMagnitude)
                {
                    peakMagnitude = magnitude;
                    peakBin = i;
                }
            }

            float peakHz = peakBin * (float)sampleRate / FftSize;

            // Fast attack, slow release so the light doesn't strobe on noise.
            // The exponential curve keeps quiet passages visible without pinning loud ones at 100%.
            float target = (float)(1.0 - Math.Exp(-rms * Sensitivity * 1.5));
            target = Math.Clamp(target, 0f, 1f);
            _smoothLevel = target > _smoothLevel
                ? _smoothLevel + (target - _smoothLevel) * 0.60f
                : _smoothLevel + (target - _smoothLevel) * 0.10f;

            // Only trust the spectrum when there is actually some signal.
            if (rms > 0.004f)
            {
                double lo = Math.Log10(40.0);
                double hi = Math.Log10(4000.0);
                double clamped = Math.Clamp(peakHz, 40f, 4000f);
                double fraction = (Math.Log10(clamped) - lo) / (hi - lo);
                _hue = (int)Math.Round(fraction * 359.0) % 360;
            }

            var now = DateTime.UtcNow;
            if ((now - _lastEmit).TotalMilliseconds < 33) return null;
            _lastEmit = now;

            return new AudioFrame
            {
                Level = _smoothLevel,
                PeakHz = peakHz,
                Hue = _hue,
                Saturation = (int)Math.Round(200 + 800 * _smoothLevel)
            };
        }

        private static float ReadSample(byte[] buffer, int offset, WaveFormat format)
        {
            int size = format.BitsPerSample / 8;
            if (offset < 0 || offset + size > buffer.Length) return 0f;

            if (format.BitsPerSample == 32 && IsFloat(format))
                return BitConverter.ToSingle(buffer, offset);

            return format.BitsPerSample switch
            {
                16 => BitConverter.ToInt16(buffer, offset) / 32768f,
                24 => (buffer[offset] | (buffer[offset + 1] << 8) | ((sbyte)buffer[offset + 2] << 16)) / 8388608f,
                32 => BitConverter.ToInt32(buffer, offset) / 2147483648f,
                _ => 0f
            };
        }

        private static readonly Guid IeeeFloatSubFormat = new("00000003-0000-0010-8000-00AA00389B71");

        /// <summary>
        /// WASAPI loopback reports 32-bit audio as <see cref="WaveFormatExtensible"/>,
        /// so checking only <see cref="WaveFormat.Encoding"/> would read floats as ints.
        /// </summary>
        private static bool IsFloat(WaveFormat format)
        {
            if (format.Encoding == WaveFormatEncoding.IeeeFloat) return true;
            if (format is WaveFormatExtensible ext)
                return ext.SubFormat == IeeeFloatSubFormat;
            return false;
        }

        public void Dispose() => Stop();
    }
}
