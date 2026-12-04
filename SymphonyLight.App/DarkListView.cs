using System;
using System.Drawing;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    /// <summary>Details ListView with a dark header and alternating rows.</summary>
    public sealed class DarkListView : ListView
    {
        public DarkListView()
        {
            OwnerDraw = true;
            View = View.Details;
            FullRowSelect = true;
            BorderStyle = BorderStyle.None;
            BackColor = Color.FromArgb(38, 38, 45);
            ForeColor = Color.Gainsboro;

            DrawColumnHeader += OnDrawColumnHeader;
            DrawItem += OnDrawItem;
            DrawSubItem += OnDrawSubItem;
        }

        private void OnDrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (var background = new SolidBrush(Color.FromArgb(32, 32, 40)))
                e.Graphics.FillRectangle(background, e.Bounds);

            TextRenderer.DrawText(
                e.Graphics,
                e.Header?.Text ?? "",
                Font,
                new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, Math.Max(1, e.Bounds.Width - 10), e.Bounds.Height),
                Color.FromArgb(150, 150, 160),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

            using var pen = new Pen(Color.FromArgb(60, 60, 70));
            e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }

        private void OnDrawItem(object? sender, DrawListViewItemEventArgs e)
        {
            // All drawing happens in DrawSubItem.
        }

        private void OnDrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
        {
            Color background = e.Item?.Selected == true
                ? Color.FromArgb(60, 90, 150)
                : (e.ItemIndex % 2 == 0 ? Color.FromArgb(38, 38, 45) : Color.FromArgb(43, 43, 51));

            using (var brush = new SolidBrush(background))
                e.Graphics.FillRectangle(brush, e.Bounds);

            TextRenderer.DrawText(
                e.Graphics,
                e.SubItem?.Text ?? "",
                Font,
                new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, Math.Max(1, e.Bounds.Width - 10), e.Bounds.Height),
                e.Item?.Selected == true ? Color.White : Color.Gainsboro,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }
}
