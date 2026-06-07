#nullable disable
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace WheelExec
{
    public enum AppTheme { Dark, Purple, Crimson, WhitePurple, Custom }

    public static class ThemeManager
    {
        public static AppTheme Current { get; private set; } = AppTheme.Dark;
        public static event Action ThemeChanged;

        // Each palette: BgMain, BgPanel, BgEditor, Border1, Border2,
        //               TxPrimary, TxSecond, TxMuted, Accent, AccentHov,
        //               AccentDim, TabActive, TabInactive, LineNum
        private static readonly Dictionary<AppTheme, string[]> Palettes = new()
        {
            [AppTheme.Dark] = new[]
            {
                "#0B0B13","#0E0E18","#0A0A11","#1C1C2E","#272740",
                "#D4D4E8","#8888A8","#3E3E58","#2563EB","#3B82F6",
                "#1D4ED8","#161628","#0E0E18","#2E2E50",
            },
            [AppTheme.Purple] = new[]
            {
                "#0C0812","#100D1A","#09060F","#2A1F48","#3D2D68",
                "#E8E0FF","#B09FE0","#5E4E8A","#8B5CF6","#A78BFA",
                "#6D28D9","#1E1535","#100D1A","#4A3880",
            },
            // Crimson — deep dark red with blood-red accents
            [AppTheme.Crimson] = new[]
            {
                "#0D0608","#110809","#0A0506","#2A0D10","#3D1318",
                "#F0D8D8","#C08888","#5A2828","#C0152A","#E0253D",
                "#8B0D1E","#1E0A0C","#110809","#4A1520",
            },
            // WhitePurple — soft mid-purple, lighter than Purple but still dark bg
            [AppTheme.WhitePurple] = new[]
            {
                "#16102A","#1C1535","#120E22","#3A2870","#5040A0",
                "#DDD5FF","#B8A8F0","#7060B8","#9B6FE8","#B48EFF",
                "#7A4FCC","#28205A","#1C1535","#6050A8",
            },
            [AppTheme.Custom] = new[]
            {
                "#0B0B13","#0E0E18","#0A0A11","#1C1C2E","#272740",
                "#D4D4E8","#8888A8","#3E3E58","#2563EB","#3B82F6",
                "#1D4ED8","#161628","#0E0E18","#2E2E50",
            },
        };

        private static readonly Dictionary<string, SolidColorBrush> _cache = new();

        public static void Apply(AppTheme theme)
        {
            Current = theme;
            _cache.Clear();
            ThemeChanged?.Invoke();
            // Patch ResourceDictionary so DynamicResource bindings update immediately
            if (Application.Current != null)
                Application.Current.Dispatcher.Invoke(ThemeApplicator.ApplyToApp);
        }

        public static void ApplyCustomPalette(string[] palette)
        {
            if (palette == null || palette.Length < 14) return;
            Palettes[AppTheme.Custom] = palette;
            Current = AppTheme.Custom;
            _cache.Clear();
            ThemeChanged?.Invoke();
            if (Application.Current != null)
                Application.Current.Dispatcher.Invoke(ThemeApplicator.ApplyToApp);
        }

        public static string[] GetCurrentPalette()
            => Palettes.TryGetValue(Current, out var p) ? p : Palettes[AppTheme.Dark];

        public static string[] GetPalette(AppTheme theme)
            => Palettes.TryGetValue(theme, out var p) ? p : Palettes[AppTheme.Dark];

        public static SolidColorBrush Get(ThemeColor key)
        {
            var palette = Palettes[Current];
            string hex = palette[(int)key];
            if (!_cache.TryGetValue(hex, out var brush))
            {
                var c = (Color)ColorConverter.ConvertFromString(hex);
                brush = new SolidColorBrush(c);
                brush.Freeze();
                _cache[hex] = brush;
            }
            return brush;
        }

        public static Color GetColor(ThemeColor key) => Get(key).Color;
        public static string GetHex(ThemeColor key) => Palettes[Current][(int)key];
    }

    public enum ThemeColor
    {
        BgMain      = 0,
        BgPanel     = 1,
        BgEditor    = 2,
        Border1     = 3,
        Border2     = 4,
        TxPrimary   = 5,
        TxSecond    = 6,
        TxMuted     = 7,
        Accent      = 8,
        AccentHov   = 9,
        AccentDim   = 10,
        TabActive   = 11,
        TabInactive = 12,
        LineNum     = 13,
    }
}
