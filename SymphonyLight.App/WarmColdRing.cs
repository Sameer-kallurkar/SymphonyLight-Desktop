using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    /// <summary>
    /// Warm/cool ring, mirroring the stock app's ColorView02: white → blue →
    /// white → amber → white around a donut. The angle is measured clockwise
    /// from the bottom (0° = bottom, 90° = left, 180° = top, 270° = right),
    /// which is exactly what command 0x13 expects.
    /// </summary>
    public sealed class WarmColdRing : Control
    {
        private static readonly Color Cold = Color.FromArgb(0x37, 0xB9, 0xFE);
        private static readonly Color Warm = Color.FromArgb(0xFE, 0xC4, 0x63);
        private static readonly Color Neutral = Color.White;

        private Bitmap? _ring;
        private int _angle = 180;
        private bool _dragging;
        private bool _hover;

        public event EventHandler? AngleChanged;

        public WarmColdRing()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);

            Size = new Size(180, 180);
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Color.FromArgb(30, 30, 36);
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Angle
        {
            get => _angle;
            set
            {
                int clamped = Math.Clamp(value, 0, 360);
                if (_angle == clamped) return;
                _angle = clamped;
                Invalidate();
                AngleChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Colour of the ring at the current angle.</summary>
        public Color CurrentColor => SampleSweep(SweepForAngle(_angle));

        /// <summary>
        /// HSV the stock app derives for a ring angle. The ring colour's blue
        /// channel drives a red/green mix that is then converted to HSV.
        /// </summary>
        public static (int hue, int sat) ColourForAngle(int angle)
        {
            var color = SampleSweep(SweepForAngle(Math.Clamp(angle, 0, 360)));
            int i = color.B * 100 / 255;
            return ColorUtil.RgbToHsvScaled(100 - i, i, 255);
        }

        // --------------------------------------------------------------- geometry

        /// <summary>Ring angle (0 = bottom, clockwise) to a GDI sweep angle (0 = right).</summary>
        private static double SweepForAngle(int angle) => (angle + 90) % 360;

        private static int AngleForPoint(float dx, float dy)
        {
            // Same expression as the stock app: atan2(dx, -dy) + 180.
            double degrees = Math.Atan2(dx, -dy) * 180.0 / Math.PI;
            int angle = (int)degrees + 180;
            return Math.Clamp(angle, 0, 360);
        }

        private PointF MarkerPoint()
        {
            float cx = Width / 2f;
            float cy = Height / 2f;
            float radius = Math.Min(cx, cy) - 4f;
            float r = radius * 0.75f;

            double radians = _angle * Math.PI / 180.0;
            return new PointF(
                cx - (float)(Math.Sin(radians) * r),
                cy + (float)(Math.Cos(radians) * r));
        }

        // ------------------------------------------------------------------ paint

        private void BuildRing()
        {
            int size = Math.Min(Width, Height);
            if (size < 16) return;

            var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            var data = bitmap.LockBits(
                new Rectangle(0, 0, size, size),
                ImageLockMode.WriteOnly,
                PixelFormat.Format32bppArgb);

            var pixels = new int[size * size];
            float center = size / 2f;
            float outer = center - 2f;
            float inner = outer * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float dy = y - center;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float distance = MathF.Sqrt(dx * dx + dy * dy);
                    if (distance > outer || distance < inner) continue;

                    double sweep = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                    if (sweep < 0) sweep += 360;

                    var color = SampleSweep(sweep);

                    // Feather both edges by one pixel.
                    float alpha = Math.Min(
                        Math.Min(outer - distance, distance - inner), 1f);
                    int a = (int)(Math.Clamp(alpha, 0f, 1f) * 255);

                    pixels[y * size + x] = (a << 24) | (color.R << 16) | (color.G << 8) | color.B;
                }
            }

            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            bitmap.UnlockBits(data);

            _ring?.Dispose();
            _ring = bitmap;
        }

        private static Color SampleSweep(double sweep)
        {
            // Stops every 90°: white, cold blue, white, warm amber, white.
            double position = sweep / 90.0;
            int index = (int)Math.Floor(position);
            if (index < 0) index = 0;
            if (index > 3) index = 3;
            double t = Math.Clamp(position - index, 0.0, 1.0);

            return index switch
            {
                0 => Lerp(Neutral, Cold, t),
                1 => Lerp(Cold, Neutral, t),
                2 => Lerp(Neutral, Warm, t),
                _ => Lerp(Warm, Neutral, t)
            };
        }

        private static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            if (_ring == null || _ring.Width != Math.Min(Width, Height))
                BuildRing();

            if (_ring != null)
            {
                int offsetX = (Width - _ring.Width) / 2;
                int offsetY = (Height - _ring.Height) / 2;
                g.DrawImageUnscaled(_ring, offsetX, offsetY);
            }

            var marker = MarkerPoint();

            if (Focused || _hover || _dragging)
            {
                using var glow = new SolidBrush(Color.FromArgb(50, 120, 190, 255));
                g.FillEllipse(glow, marker.X - 12, marker.Y - 12, 24, 24);
            }

            using (var fill = new SolidBrush(Color.FromArgb(240, 240, 246)))
                g.FillEllipse(fill, marker.X - 7, marker.Y - 7, 14, 14);

            using var pen = new Pen(Color.FromArgb(40, 40, 48));
            g.DrawEllipse(pen, marker.X - 7, marker.Y - 7, 14, 14);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            _ring?.Dispose();
            _ring = null;
        }

        // ------------------------------------------------------------------ mouse

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            Focus();
            _dragging = true;
            Capture = true;
            Pick(e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_dragging) Pick(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            _dragging = false;
            Capture = false;
            Invalidate();
        }

        private void Pick(Point point)
        {
            float cx = Width / 2f;
            float cy = Height / 2f;
            Angle = AngleForPoint(point.X - cx, point.Y - cy);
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
            Invalidate();
            base.OnMouseLeave(e);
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
                    Angle -= 5;
                    e.Handled = true;
                    break;
                case Keys.Right:
                case Keys.Up:
                    Angle += 5;
                    e.Handled = true;
                    break;
                case Keys.PageDown:
                    Angle -= 30;
                    e.Handled = true;
                    break;
                case Keys.PageUp:
                    Angle += 30;
                    e.Handled = true;
                    break;
                case Keys.Home:
                    Angle = 0;
                    e.Handled = true;
                    break;
                case Keys.End:
                    Angle = 360;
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

        protected override void Dispose(bool disposing)
        {
            if (disposing) _ring?.Dispose();
            base.Dispose(disposing);
        }
    }
}
