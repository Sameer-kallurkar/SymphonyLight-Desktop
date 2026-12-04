using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    /// <summary>Small horizontal audio level bar.</summary>
    public sealed class LevelMeter : Control
    {
        private float _level;

        public LevelMeter()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            Height = 14;
            BackColor = Color.FromArgb(45, 45, 52);
        }

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public float Level
        {
            get => _level;
            set
            {
                _level = Math.Clamp(value, 0f, 1f);
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.FromArgb(38, 38, 44));

            int fill = (int)((Width - 2) * _level);
            if (fill > 0)
            {
                using var brush = new LinearGradientBrush(
                    new Rectangle(1, 1, Math.Max(1, Width - 2), Height - 2),
                    Color.FromArgb(80, 220, 120),
                    Color.FromArgb(240, 120, 40),
                    LinearGradientMode.Horizontal);
                g.FillRectangle(brush, 1, 1, fill, Height - 2);
            }

            using var pen = new Pen(Color.FromArgb(70, 70, 80));
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
