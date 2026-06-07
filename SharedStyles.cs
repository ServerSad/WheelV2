#nullable disable
using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;

namespace WheelExec
{
    public static class Palette
    {
        public static Color C(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return Colors.Transparent; }
        }

        public static SolidColorBrush B(string hex) => new SolidColorBrush(C(hex));
        public static string[] P => ThemeManager.GetCurrentPalette();
        public static Color BgMain    => C(P[0]);
        public static Color BgPanel   => C(P[1]);
        public static Color BgEditor  => C(P[2]);
        public static Color Border1   => C(P[3]);
        public static Color Border2   => C(P[4]);
        public static Color TxPrimary => C(P[5]);
        public static Color TxSecond  => C(P[6]);
        public static Color TxMuted   => C(P[7]);
        public static Color Accent    => C(P[8]);
        public static Color AccentHov => C(P[9]);
        public static Color AccentDim => C(P[10]);
    }

    public static class ThemeApplicator
    {
        public static void ApplyToApp()
        {
            var p = ThemeManager.GetCurrentPalette();
            if (p == null || p.Length < 14) return;

            var bgMain    = Palette.C(p[0]);
            var bgPanel   = Palette.C(p[1]);
            var border1   = Palette.C(p[3]);
            var border2   = Palette.C(p[4]);
            var txPrimary = Palette.C(p[5]);
            var txSecond  = Palette.C(p[6]);
            var txMuted   = Palette.C(p[7]);
            var accent    = Palette.C(p[8]);
            var accentHov = Palette.C(p[9]);
            var accentDim = Palette.C(p[10]);

            var inputBg     = Darken(bgMain, 0.04f);
            var hoverBg     = Lighten(bgMain, 0.06f);
            var ghostBorder = Lighten(border1, 0.05f);
            var ghostFg     = Lerp(txMuted, txSecond, 0.5f);
            var toggleTrack = Lerp(bgPanel, border1, 0.5f);
            var toggleThumb = Lerp(border2, txMuted, 0.3f);
            var scrollThumb = Lerp(border1, border2, 0.6f);
            var scrollHov   = Lerp(border2, accent, 0.4f);
            var menuBg      = Lerp(bgMain, bgPanel, 0.5f);
            var menuHi      = Lighten(border1, 0.08f);

            var rd = Application.Current.Resources;

            Set(rd, "AccentBtnBg",        accent);
            Set(rd, "AccentBtnBgHov",     accentHov);
            Set(rd, "AccentBtnBgPress",   accentDim);
            Set(rd, "AccentBtnFg",        txPrimary);
            Set(rd, "GhostBtnFg",         ghostFg);
            Set(rd, "GhostBtnBorder",     ghostBorder);
            Set(rd, "GhostBtnBgHov",      hoverBg);
            Set(rd, "GhostBtnBorderHov",  Lerp(ghostBorder, accent, 0.3f));
            Set(rd, "GhostBtnFgHov",      Lerp(txSecond, txPrimary, 0.5f));
            Set(rd, "GhostBtnBgPress",    Lighten(hoverBg, 0.04f));
            Set(rd, "WinBtnFg",           Lerp(border2, txMuted, 0.4f));
            Set(rd, "WinBtnBgHov",        hoverBg);
            Set(rd, "WinBtnFgHov",        Lerp(txSecond, txPrimary, 0.6f));
            Set(rd, "WinBtnBgPress",      Lighten(hoverBg, 0.05f));
            Set(rd, "ToggleTrackOff",     toggleTrack);
            Set(rd, "ToggleTrackBdrOff",  border1);
            Set(rd, "ToggleThumbOff",     toggleThumb);
            Set(rd, "ToggleTrackOn",      accent);
            Set(rd, "ToggleTrackBdrOn",   accentHov);
            Set(rd, "ToggleThumbOn",      txPrimary);
            Set(rd, "ToggleFg",           txSecond);
            Set(rd, "ScrollThumb",        scrollThumb);
            Set(rd, "ScrollThumbHov",     scrollHov);
            Set(rd, "ScrollThumbDrag",    Lerp(accent, txSecond, 0.4f));
            Set(rd, "InputBg",            inputBg);
            Set(rd, "InputFg",            txPrimary);
            Set(rd, "InputBorder",        border1);
            Set(rd, "InputBorderFocus",   Lerp(border2, accent, 0.5f));
            Set(rd, "InputBgFocus",       Darken(inputBg, 0.03f));
            Set(rd, "InputCaret",         accentHov);
            Set(rd, "MenuBg",             menuBg);
            Set(rd, "MenuBorder",         border1);
            Set(rd, "MenuItemFg",         txSecond);
            Set(rd, "MenuItemBgHov",      menuHi);
            Set(rd, "MenuItemFgHov",      txPrimary);
            Set(rd, "MenuItemBgPress",    Lighten(menuHi, 0.04f));
            Set(rd, "SeparatorColor",     border1);
            Set(rd, "DynBgMain",          bgMain);
            Set(rd, "DynBgPanel",         bgPanel);
            Set(rd, "DynBorder1",         border1);
            Set(rd, "DynBorder2",         border2);
            Set(rd, "DynTxPrimary",       txPrimary);
            Set(rd, "DynTxSecond",        txSecond);
            Set(rd, "DynTxMuted",         txMuted);
            Set(rd, "DynAccent",          accent);

            // Update drop shadow on all float windows to use accent color
            try
            {
                foreach (System.Windows.Window w in System.Windows.Application.Current.Windows)
                {
                    if (w.Content is System.Windows.Controls.Border rb)
                    {
                        var inner = rb.Child as System.Windows.Controls.Border;
                        if (inner?.Effect is System.Windows.Media.Effects.DropShadowEffect dse)
                        {
                            dse.Color = ThemeApplicator.Lerp(Colors.Black, accent, 0.25f);
                        }
                    }
                }
            }
            catch { }
        }

        private static void Set(ResourceDictionary rd, string key, Color c)
        {
            var b = new SolidColorBrush(c); b.Freeze(); rd[key] = b;
        }

        public static Color Lerp(Color a, Color b, float t) =>
            Color.FromArgb((byte)(a.A+(b.A-a.A)*t),(byte)(a.R+(b.R-a.R)*t),(byte)(a.G+(b.G-a.G)*t),(byte)(a.B+(b.B-a.B)*t));

        public static Color Lighten(Color c, float amt) =>
            Color.FromArgb(c.A, Clamp(c.R+(int)(255*amt)), Clamp(c.G+(int)(255*amt)), Clamp(c.B+(int)(255*amt)));

        public static Color Darken(Color c, float amt) =>
            Color.FromArgb(c.A, Clamp(c.R-(int)(255*amt)), Clamp(c.G-(int)(255*amt)), Clamp(c.B-(int)(255*amt)));

        private static byte Clamp(int v) => (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
    }
}
