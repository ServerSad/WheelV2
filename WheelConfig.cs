#nullable disable
using System;
using System.IO;
using System.Text.Json;

namespace WheelExec
{
    public class WheelUiConfig
    {
        public bool   AutoInject          { get; set; } = false;
        public bool   AlwaysOnTop         { get; set; } = false;
        public bool   DiscordRpc          { get; set; } = true;
        public bool   DiscordCustom       { get; set; } = false;
        public string DiscordCustomLine1  { get; set; } = "";
        public string DiscordCustomLine2  { get; set; } = "";
        public bool   ConsoleRedir        { get; set; } = false;
        public string ConsoleFilter       { get; set; } = "MESSAGE_OUTPUT";
        public bool   UnlockFps           { get; set; } = false;
        public int    MaxFps              { get; set; } = 60;
        public string Theme               { get; set; } = "Dark";
        public string StartPage           { get; set; } = "home";
        public bool   ScriptsOpen         { get; set; } = false;
        public bool   WorkspaceOpen       { get; set; } = true;
        public bool   AutoExecOpen        { get; set; } = false;
        public double WindowLeft          { get; set; } = -1;
        public double WindowTop           { get; set; } = -1;
        public double WindowWidth         { get; set; } = 1060;
        public double WindowHeight        { get; set; } = 620;

        public bool   EditorBgEnabled     { get; set; } = false;
        public string EditorBgSource      { get; set; } = "";
        public double EditorBgOpacity     { get; set; } = 0.18;
        public bool   EditorBgBlur        { get; set; } = false;

        public bool   AutoSave            { get; set; } = false;
        public int    AutoSaveDelayMs     { get; set; } = 1500;
        public string AutoSaveFolder      { get; set; } = "Scripts";   // Scripts | Workspace | AutoExec | Custom
        public string AutoSaveCustomPath  { get; set; } = "";
        public string AutoSaveFileName    { get; set; } = "autosave.lua";

        public System.Collections.Generic.List<string> AutoExecDisabled { get; set; } = new();

        public bool   CustomTabEnabled    { get; set; } = false;
        public string CustomTabName       { get; set; } = "Dashboard";
        public string CustomTabBg         { get; set; } = "#0D0D14";
        public System.Collections.Generic.List<CustomWidget> CustomWidgets { get; set; } = new();

        public string HubProvider         { get; set; } = "all";

        public string[] CustomThemePalette { get; set; } = new[]
        {
            "#0B0B13","#0E0E18","#0A0A11","#1C1C2E","#272740",
            "#D4D4E8","#8888A8","#3E3E58","#2563EB","#3B82F6",
            "#1D4ED8","#161628","#0E0E18","#2E2E50",
        };
    }

    public class CustomWidget
    {
        public string Type      { get; set; } = "button";
        public string Label     { get; set; } = "Button";
        public string Script    { get; set; } = "";
        public string Color     { get; set; } = "#1A4BCC";
        public string TextColor { get; set; } = "#CCCCDD";
        public int    FontSize  { get; set; } = 12;
        public bool   Bold      { get; set; } = false;
        public string ImageUrl  { get; set; } = "";
        public int    Order     { get; set; } = 0;
        public double PosX      { get; set; } = -1;
        public double PosY      { get; set; } = -1;
        public double SizeW     { get; set; } = -1;
        public double SizeH     { get; set; } = -1;
    }

    public static class WheelConfig
    {
        private static readonly string ConfigPath =
            Path.Combine(@"C:\Cosmic", "WheelUi_Config.json");

        public static WheelUiConfig Current { get; private set; } = new();

        public static void Load()
        {
            try
            {
                Directory.CreateDirectory(@"C:\Cosmic");
                if (File.Exists(ConfigPath))
                    Current = JsonSerializer.Deserialize<WheelUiConfig>(
                        File.ReadAllText(ConfigPath)) ?? new();
                if (Current.CustomThemePalette == null || Current.CustomThemePalette.Length < 14)
                    Current.CustomThemePalette = new[]
                    {
                        "#0B0B13","#0E0E18","#0A0A11","#1C1C2E","#272740",
                        "#D4D4E8","#8888A8","#3E3E58","#2563EB","#3B82F6",
                        "#1D4ED8","#161628","#0E0E18","#2E2E50",
                    };
            }
            catch { Current = new(); }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(@"C:\Cosmic");
                File.WriteAllText(ConfigPath,
                    JsonSerializer.Serialize(Current,
                        new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }

        private static System.Threading.CancellationTokenSource _saveCts;
        public static void SaveAsync()
        {
            _saveCts?.Cancel();
            _saveCts = new System.Threading.CancellationTokenSource();
            var token = _saveCts.Token;
            var snapshot = JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true });
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    if (token.IsCancellationRequested) return;
                    Directory.CreateDirectory(@"C:\Cosmic");
                    File.WriteAllText(ConfigPath, snapshot);
                }
                catch { }
            }, token);
        }
    }
}
