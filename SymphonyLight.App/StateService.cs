using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace SymphonyLight.App
{
    /// <summary>A named colour saved from the Colour page.</summary>
    public sealed class SavedColor
    {
        public string Name { get; set; } = "";
        public string Hex { get; set; } = "#FFFFFF";
    }

    /// <summary>A 2–3 colour palette used by the reactive microphone/music effects.</summary>
    public sealed class SavedTheme
    {
        public string Name { get; set; } = "";
        public List<string> Colors { get; set; } = new();
    }

    /// <summary>Everything that survives an app restart.</summary>
    public sealed class AppState
    {
        // Colour / power
        public int Hue { get; set; } = 0;
        public int Saturation { get; set; } = 1000;
        public int LastR { get; set; } = -1;             // exact last colour, for the Hex/RGB inputs
        public int LastG { get; set; } = -1;             // -1 = not recorded yet (old state file)
        public int LastB { get; set; } = -1;
        public string LastHex { get; set; } = "";
        public int Brightness { get; set; } = 500;
        public int ModeIndex { get; set; } = 0;          // 0-based, 0 = automatic loop
        public bool ModeActive { get; set; } = false;    // true = last selection was a mode, not a colour
        public int ColorMode { get; set; } = 0;          // 0 = HSV wheel/presets, 1 = warm/cool ring
        public int WarmColdAngle { get; set; } = 180;    // 0..360, 0 = coolest, 180 = warmest
        public bool PowerOn { get; set; } = true;

        // Startup
        public bool StartMinimized { get; set; } = true; // boot straight to the tray

        // Device
        public string? DeviceId { get; set; }
        public string? DeviceName { get; set; }
        public string? DeviceAddress { get; set; }        // "AA:BB:CC:DD:EE:FF" for direct connects
        public bool AutoConnect { get; set; } = true;

        // Mic
        public int MicSource { get; set; } = 0;          // 0 = light's mic, 1 = app/phone audio
        public int MicMode { get; set; } = 1;            // 1..4
        public int MicSensitivity { get; set; } = 50;    // 0..100
        public int MusicSensitivity { get; set; } = 50;  // 0..100

        // Reactive colour (0 = rainbow, 1 = current static colour, 2 = palette theme)
        public int MicThemeMode { get; set; } = 0;
        public string? MicThemeName { get; set; }
        public int MusicThemeMode { get; set; } = 0;
        public string? MusicThemeName { get; set; }

        // Custom presets / themes
        public List<SavedColor> CustomPresets { get; set; } = new();
        public List<SavedTheme> CustomThemes { get; set; } = new();

        // Schedule
        public bool TimerOnEnabled { get; set; }
        public int TimerOnHour { get; set; } = 18;
        public int TimerOnMinute { get; set; } = 0;
        public int TimerOnDays { get; set; } = 0x7F;
        public bool TimerOffEnabled { get; set; }
        public int TimerOffHour { get; set; } = 23;
        public int TimerOffMinute { get; set; } = 0;
        public int TimerOffDays { get; set; } = 0x7F;

        // Window
        public int WindowX { get; set; } = int.MinValue;
        public int WindowY { get; set; } = int.MinValue;
        public int WindowWidth { get; set; } = 1000;
        public int WindowHeight { get; set; } = 720;
        public bool WindowMaximized { get; set; }
        public string LastPanel { get; set; } = "device";

        public DateTime LastSaved { get; set; } = DateTime.Now;
    }

    public static class StateService
    {
        private static readonly object SaveLock = new();

        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SymphonyLight");

        private static readonly string StateFile = Path.Combine(AppDataDir, "state.json");

        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        public static AppState Current { get; set; } = new();

        public static string StatePath => StateFile;

        public static void Load()
        {
            try
            {
                if (!File.Exists(StateFile)) return;
                var json = File.ReadAllText(StateFile);
                var state = JsonSerializer.Deserialize<AppState>(json);
                if (state != null)
                {
                    // A hand-edited or old file may contain null collections.
                    state.CustomPresets ??= new();
                    state.CustomThemes ??= new();
                    foreach (var theme in state.CustomThemes)
                        theme.Colors ??= new();

                    Current = state;
                }
            }
            catch
            {
                // Corrupt state should never stop the app from starting.
            }
        }

        public static void Save()
        {
            lock (SaveLock)
            {
                try
                {
                    Directory.CreateDirectory(AppDataDir);
                    Current.LastSaved = DateTime.Now;

                    var json = JsonSerializer.Serialize(Current, JsonOptions);
                    var temp = StateFile + ".tmp";
                    File.WriteAllText(temp, json);
                    File.Move(temp, StateFile, overwrite: true);
                }
                catch
                {
                    // Ignore disk errors; state is a convenience, not a requirement.
                }
            }
        }

        public static void SaveAsync() => Task.Run(Save);
    }
}
