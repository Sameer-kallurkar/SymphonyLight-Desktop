using System;
using Microsoft.Win32;
using System.Windows.Forms;

namespace SymphonyLight.App
{
    public static class AutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "SymphonyLight";

        public static bool IsEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
                return key?.GetValue(ValueName) != null;
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
                if (key == null) return;

                if (enabled)
                {
                    // Boot straight to the tray when the user asked for it.
                    string arguments = StateService.Current.StartMinimized ? " --minimized" : "";
                    key.SetValue(ValueName, $"\"{Application.ExecutablePath}\"{arguments}");
                }
                else
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                }
            }
            catch
            {
                // Registry may be locked down; auto-start is optional.
            }
        }
    }
}
