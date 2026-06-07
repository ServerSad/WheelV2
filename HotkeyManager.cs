#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace WheelExec
{
    public class HotkeyBinding
    {
        public string Action  { get; set; }
        public Key    Key     { get; set; } = Key.None;
        public bool   Ctrl    { get; set; }
        public bool   Alt     { get; set; }
        public bool   Shift   { get; set; }
        public bool   Enabled { get; set; } = false;

        public string Display =>
            Key == Key.None ? "None" :
            (Ctrl  ? "Ctrl+"  : "") +
            (Alt   ? "Alt+"   : "") +
            (Shift ? "Shift+" : "") +
            Key.ToString();
    }

    public static class HotkeyManager
    {
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private const uint MOD_ALT      = 0x0001;
        private const uint MOD_CONTROL  = 0x0002;
        private const uint MOD_SHIFT    = 0x0004;
        private const uint MOD_NOREPEAT = 0x4000;
        private const int  WM_HOTKEY    = 0x0312;
        private const int  ID_BASE      = 0xBEEF;

        private static readonly string HkFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "WheelExec", "hotkeys.json");

        public static List<HotkeyBinding> Bindings { get; set; } = new()
        {
            new() { Action="Execute",  Key=Key.None, Enabled=false },
            new() { Action="NewTab",   Key=Key.None, Enabled=false },
            new() { Action="NextTab",  Key=Key.None, Enabled=false },
            new() { Action="SaveFile", Key=Key.None, Enabled=false },
            new() { Action="OpenFile", Key=Key.None, Enabled=false },
            new() { Action="Inject",   Key=Key.None, Enabled=false },
        };

        private static IntPtr     _hwnd   = IntPtr.Zero;
        private static HwndSource _source;

        public static event Action<string> OnAction;

        public static void Load()
        {
            if (!File.Exists(HkFile)) return;
            try
            {
                var loaded = JsonSerializer.Deserialize<List<HotkeyBinding>>(File.ReadAllText(HkFile));
                if (loaded != null) Bindings = loaded;
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(HkFile));
                File.WriteAllText(HkFile, JsonSerializer.Serialize(Bindings,
                    new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }

        public static void Register(Window window)
        {
            _hwnd = new WindowInteropHelper(window).Handle;
            _source = HwndSource.FromHwnd(_hwnd);
            _source?.AddHook(WndProc);
            RefreshAll();
        }

        public static void Unregister()
        {
            UnregisterAll();
            _source?.RemoveHook(WndProc);
        }

        public static void RefreshAll()
        {
            UnregisterAll();
            for (int i = 0; i < Bindings.Count; i++)
            {
                var b = Bindings[i];
                if (!b.Enabled || b.Key == Key.None) continue;
                uint mods = MOD_NOREPEAT;
                if (b.Ctrl)  mods |= MOD_CONTROL;
                if (b.Alt)   mods |= MOD_ALT;
                if (b.Shift) mods |= MOD_SHIFT;
                uint vk = (uint)KeyInterop.VirtualKeyFromKey(b.Key);
                RegisterHotKey(_hwnd, ID_BASE + i, mods, vk);
            }
        }

        private static void UnregisterAll()
        {
            if (_hwnd == IntPtr.Zero) return;
            for (int i = 0; i < Bindings.Count; i++)
                UnregisterHotKey(_hwnd, ID_BASE + i);
        }

        private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY)
            {
                int id = wParam.ToInt32() - ID_BASE;
                if (id >= 0 && id < Bindings.Count)
                {
                    OnAction?.Invoke(Bindings[id].Action);
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }
    }
}
