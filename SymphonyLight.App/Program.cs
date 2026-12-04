using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    internal static class SingleInstance
    {
        public const string MutexName = @"Local\SymphonyLight.SingleInstance";
        public const string ShowEventName = @"Local\SymphonyLight.Show";
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            ApplicationConfiguration.Initialize();

            Application.ThreadException += (_, e) => HandleFatal(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => HandleFatal(e.ExceptionObject as Exception);

            StateService.Load();

            if (args.Contains("--dump-ui"))
            {
                DumpUiToFile();
                return;
            }

            bool startMinimized =
                args.Contains("--minimized", StringComparer.OrdinalIgnoreCase) ||
                args.Contains("--tray", StringComparer.OrdinalIgnoreCase);

            using var mutex = new Mutex(initiallyOwned: true, SingleInstance.MutexName, out bool isFirstInstance);
            if (!isFirstInstance)
            {
                // A silent boot-to-tray launch should not pop up an already
                // running window; an ordinary second launch should.
                if (!startMinimized) SignalRunningInstance();
                return;
            }

            try
            {
                Application.Run(new MainForm(startMinimized));
            }
            catch (Exception ex)
            {
                HandleFatal(ex);
            }
            finally
            {
                StateService.Save();
            }
        }

        /// <summary>Ask the instance that is already running to show its window.</summary>
        private static void SignalRunningInstance()
        {
            try
            {
                if (EventWaitHandle.TryOpenExisting(SingleInstance.ShowEventName, out var show))
                {
                    show.Set();
                    show.Dispose();
                }
            }
            catch
            {
                // If signalling fails there is nothing useful to show the user.
            }
        }

        /// <summary>Diagnostic: writes the live control tree to %TEMP%\symphony-ui.txt.</summary>
        private static void DumpUiToFile()
        {
            using var form = new MainForm();
            form.Show();
            Application.DoEvents();

            string path = Path.Combine(Path.GetTempPath(), "symphony-ui.txt");
            using var writer = new StreamWriter(path);
            DumpControl(form, "", writer);

            form.Close();
            form.Dispose();
        }

        private static void DumpControl(Control control, string indent, TextWriter writer)
        {
            string text = control.Text.Replace("\r", " ").Replace("\n", " ");
            if (text.Length > 60) text = text[..60] + "…";

            writer.WriteLine(
                $"{indent}{control.GetType().Name} bounds=({control.Left},{control.Top},{control.Width}x{control.Height}) " +
                $"visible={control.Visible} text='{text}'");

            foreach (Control child in control.Controls)
                DumpControl(child, indent + "  ", writer);
        }

        private static void HandleFatal(Exception? exception)
        {
            if (exception == null) return;

            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "SymphonyLight");
                Directory.CreateDirectory(dir);
                File.AppendAllText(
                    Path.Combine(dir, "error.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {exception}\r\n\r\n");
            }
            catch
            {
                // Logging must never mask the original error.
            }

            MessageBox.Show(
                "SymphonyLight hit an unexpected error:\n\n" + exception.Message,
                "SymphonyLight",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}
