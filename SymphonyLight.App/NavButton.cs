using System;
using System.Drawing;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    /// <summary>Sidebar navigation item drawn by hand so it matches the dark theme.</summary>
    public sealed class NavButton : Control
    {
        private bool _selected;
        private bool _hover;

        public NavButton()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);

            Height = 42;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.5f);
            TabStop = false;
        }

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
            }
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;

            Color background = _selected
                ? Color.FromArgb(46, 46, 56)
                : _hover
                    ? Color.FromArgb(32, 32, 40)
                    : Color.FromArgb(22, 22, 27);

            g.Clear(background);

            if (_selected)
            {
                using var accent = new SolidBrush(Color.FromArgb(90, 150, 240));
                g.FillRectangle(accent, 0, 8, 3, Height - 16);
            }

            TextRenderer.DrawText(
                g,
                Text,
                Font,
                new Rectangle(22, 0, Math.Max(1, Width - 26), Height),
                _selected ? Color.White : Color.FromArgb(165, 165, 175),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }
}
