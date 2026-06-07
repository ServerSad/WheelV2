#nullable disable
using System;
using System.IO;
using System.Text.Json;

namespace WheelExec
{
    public class AppSettings
    {
        public AppTheme Theme        { get; set; } = AppTheme.Dark;
        public int      MaxFps       { get; set; } = 60;
        public bool     UnlockFps    { get; set; } = false;
        public bool     ConsoleRedir { get; set; } = false;
        public bool     AlwaysOnTop  { get; set; } = false;
        public string   StartPage    { get; set; } = "home";
    }

    public static class SettingsManager
    {
        private static readonly string Dir  = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WheelExec");
        private static readonly string File = Path.Combine(Dir, "settings.json");

        public static AppSettings Current { get; private set; } = new();

        public static void Load()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                if (System.IO.File.Exists(File))
                    Current = JsonSerializer.Deserialize<AppSettings>(System.IO.File.ReadAllText(File)) ?? new();
            }
            catch { Current = new(); }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                System.IO.File.WriteAllText(File,
                    JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }
    }
}
