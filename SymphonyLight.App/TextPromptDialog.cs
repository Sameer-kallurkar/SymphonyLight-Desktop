using System;
using System.Drawing;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    /// <summary>Small dark-theme dialog used to name a saved colour preset.</summary>
    public sealed class TextPromptDialog : Form
    {
        private readonly TextBox _box;

        public string Value => _box.Text.Trim();

        public TextPromptDialog(string title, string prompt, string initial = "")
        {
            Text = title;
            Size = new Size(400, 190);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(30, 30, 36);
            ForeColor = Color.Gainsboro;
            Font = new Font("Segoe UI", 9.5f);

            Controls.Add(new Label
            {
                Text = prompt,
                Location = new Point(16, 14),
                Size = new Size(356, 38),
                ForeColor = Color.Gray
            });

            _box = new TextBox
            {
                Text = initial,
                Location = new Point(16, 58),
                Size = new Size(352, 26),
                BackColor = Color.FromArgb(45, 45, 52),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            Controls.Add(_box);

            var ok = new Button
            {
                Text = "Save",
                Location = new Point(206, 104),
                Size = new Size(80, 30),
                DialogResult = DialogResult.OK,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(45, 110, 70),
                ForeColor = Color.White
            };
            ok.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);

            var cancel = new Button
            {
                Text = "Cancel",
                Location = new Point(294, 104),
                Size = new Size(76, 30),
                DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(55, 55, 64),
                ForeColor = Color.White
            };
            cancel.FlatAppearance.BorderColor = Color.FromArgb(80, 80, 90);

            Controls.Add(ok);
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
