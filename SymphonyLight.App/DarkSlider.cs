using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    /// <summary>
    /// Hand-drawn horizontal slider. The stock <see cref="TrackBar"/> cannot be
    /// themed and renders as a light control on a dark panel, so this replaces it
    /// wherever the app needs a value slider.
    /// </summary>
    public sealed class DarkSlider : Control
    {
        private const int TrackHeight = 6;
        private const int ThumbRadius = 8;
        private const int SidePad = 11;

        private int _minimum;
        private int _maximum = 100;
        private int _value;
        private bool _dragging;
        private bool _hover;

        public event EventHandler? ValueChanged;

        public DarkSlider()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);

            Height = 28;
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Color.FromArgb(30, 30, 36);
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Minimum
        {
            get => _minimum;
            set
            {
                if (_minimum == value) return;
                _minimum = value;
                if (_maximum <= _minimum) _maximum = _minimum + 1;
                if (_value < _minimum) Value = _minimum;
                Invalidate();
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Maximum
        {
            get => _maximum;
            set
            {
                if (_maximum == value) return;
                _maximum = value;
                if (_maximum <= _minimum) _minimum = _maximum - 1;
                if (_value > _maximum) Value = _maximum;
                Invalidate();
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Value
        {
            get => _value;
            set
            {
                int clamped = Math.Clamp(value, _minimum, _maximum);
                if (_value == clamped) return;
                _value = clamped;
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int LargeChange
        {
            get => Math.Max(1, (_maximum - _minimum) / 10);
        }

        // --------------------------------------------------------------- geometry

        private float ThumbX()
        {
            int span = _maximum - _minimum;
            if (span <= 0) return SidePad;

            float usable = Width - SidePad * 2 - 1;
            float t = (_value - _minimum) / (float)span;
            return SidePad + t * usable;
        }

        private void SetFromX(int x)
        {
            float usable = Width - SidePad * 2 - 1;
            if (usable <= 0) return;

            float t = (x - SidePad) / usable;
            t = Math.Clamp(t, 0f, 1f);

            Value = _minimum + (int)MathF.Round(t * (_maximum - _minimum));
        }

        // ------------------------------------------------------------------ paint

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            int trackTop = (Height - TrackHeight) / 2;
            int left = SidePad;
            int right = Width - SidePad - 1;
            if (right <= left) return;

            float thumbX = ThumbX();

            using (var trackPath = RoundedRect(new RectangleF(left, trackTop, right - left, TrackHeight), TrackHeight / 2f))
            using (var trackBrush = new SolidBrush(Color.FromArgb(58, 58, 68)))
                g.FillPath(trackBrush, trackPath);

            float fillWidth = Math.Max(0f, thumbX - left);
            if (fillWidth > 0.5f)
            {
                using var fillPath = RoundedRect(
                    new RectangleF(left, trackTop, Math.Max(TrackHeight, fillWidth), TrackHeight),
                    TrackHeight / 2f);

                Color accent = Enabled
                    ? Color.FromArgb(90, 150, 240)
                    : Color.FromArgb(80, 80, 90);

                using var fillBrush = new SolidBrush(accent);
                g.FillPath(fillBrush, fillPath);
            }

            float cy = Height / 2f;

            if (Focused || _hover || _dragging)
            {
                using var glow = new SolidBrush(Color.FromArgb(45, 120, 190, 255));
                g.FillEllipse(glow, thumbX - ThumbRadius - 4, cy - ThumbRadius - 4,
                    (ThumbRadius + 4) * 2, (ThumbRadius + 4) * 2);
            }

            using (var thumbBrush = new SolidBrush(Enabled
                       ? Color.FromArgb(238, 238, 244)
                       : Color.FromArgb(140, 140, 148)))
                g.FillEllipse(thumbBrush, thumbX - ThumbRadius, cy - ThumbRadius,
                    ThumbRadius * 2, ThumbRadius * 2);

            using var thumbPen = new Pen(Color.FromArgb(70, 70, 82));
            g.DrawEllipse(thumbPen, thumbX - ThumbRadius, cy - ThumbRadius,
                ThumbRadius * 2, ThumbRadius * 2);
        }

        private static GraphicsPath RoundedRect(RectangleF rect, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2;

            if (rect.Width <= d || rect.Height <= d)
            {
                path.AddEllipse(rect);
                return path;
            }

            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // ------------------------------------------------------------------ mouse

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            Focus();
            _dragging = true;
            Capture = true;
            SetFromX(e.X);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (_dragging)
            {
                SetFromX(e.X);
                return;
            }

            // Cursor feedback only when actually near the thumb.
            Cursor = Math.Abs(e.X - ThumbX()) <= ThumbRadius + 3 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            _dragging = false;
            Capture = false;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Cursor = Cursors.Hand;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);

            int step = e.Delta > 0 ? 1 : -1;
            Value = _value + step;
        }

        // --------------------------------------------------------------- keyboard

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Home:
                case Keys.End:
                    return true;
                default:
                    return base.IsInputKey(keyData);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            switch (e.KeyCode)
            {
                case Keys.Left:
                case Keys.Down:
                    Value = _value - 1;
                    e.Handled = true;
                    break;
                case Keys.Right:
                case Keys.Up:
                    Value = _value + 1;
                    e.Handled = true;
                    break;
                case Keys.PageDown:
                    Value = _value - LargeChange;
                    e.Handled = true;
                    break;
                case Keys.PageUp:
                    Value = _value + LargeChange;
                    e.Handled = true;
                    break;
                case Keys.Home:
                    Value = _minimum;
                    e.Handled = true;
                    break;
                case Keys.End:
                    Value = _maximum;
                    e.Handled = true;
                    break;
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
            base.OnEnabledChanged(e);
        }
    }
}
