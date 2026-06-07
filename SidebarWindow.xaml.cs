#nullable disable
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Color         = System.Windows.Media.Color;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace WheelExec
{
    public partial class SidebarWindow : Window
    {
        private bool   _expanded;
        private Border _activeIco;

        private struct NavEntry
        {
            public Border    Ico;
            public TextBlock Glyph;
            public BaseFloatWindow Win;
        }
        private NavEntry[] _nav;

        private Color _colActive, _colOpen, _colInactive, _colHoverBg;
        private static readonly Color ColExitHover = Color.FromRgb(0x55, 0x0A, 0x0A);

        public SidebarWindow() => InitializeComponent();

        private void Window_Loaded(object s, RoutedEventArgs e)
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Left;
            Top  = wa.Top + (wa.Height - Height) / 2;
            WindowManager.Sidebar = this;

            _nav = new[]
            {
                new NavEntry { Ico = IcoHome,     Glyph = Glyph(IcoHome),     Win = WindowManager.Home          },
                new NavEntry { Ico = IcoEditor,   Glyph = Glyph(IcoEditor),   Win = WindowManager.Editor        },
                new NavEntry { Ico = IcoHub,      Glyph = Glyph(IcoHub),      Win = WindowManager.Hub           },
                new NavEntry { Ico = IcoClients,  Glyph = Glyph(IcoClients),  Win = WindowManager.ClientManager },
                new NavEntry { Ico = IcoSettings, Glyph = Glyph(IcoSettings), Win = WindowManager.Settings      },
            };

            // Set up icon scale transforms for hover animation
            foreach (var n in _nav)
            {
                if (n.Glyph != null)
                {
                    n.Glyph.RenderTransformOrigin = new Point(0.5, 0.5);
                    n.Glyph.RenderTransform = new ScaleTransform(1, 1);
                }
                n.Win.VisibilityToggled += (win, vis) =>
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                        new Action(RefreshColors));
            }

            ThemeManager.ThemeChanged += () =>
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    new Action(ApplySidebarTheme));

            _activeIco = IcoHome;
            ApplySidebarTheme();
        }

        private static TextBlock Glyph(Border b) => b.Child as TextBlock;

        private void ApplySidebarTheme()
        {
            var p = ThemeManager.GetCurrentPalette();
            if (p == null || p.Length < 14) return;

            var bgPanel = Palette.C(p[1]);
            var bgMain  = Palette.C(p[0]);
            var border1 = Palette.C(p[3]);
            var accent  = Palette.C(p[8]);
            var muted   = Palette.C(p[7]);

            var grad = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(0, 1)
            };
            grad.GradientStops.Add(new GradientStop(bgPanel, 0));
            grad.GradientStops.Add(new GradientStop(bgMain,  1));
            Strip.Background  = grad;
            Strip.BorderBrush = new SolidColorBrush(border1);

            if (Strip.Effect is DropShadowEffect dse)
                dse.Color = accent;

            foreach (var child in DotsPanel.Children)
                if (child is System.Windows.Shapes.Ellipse ell)
                    ell.Fill = new SolidColorBrush(muted);

            var iconsStack = IconsPanel.Children[0] as StackPanel;
            if (iconsStack != null)
                foreach (var child in iconsStack.Children)
                    if (child is Border sep && sep.Height == 1)
                        sep.Background = new SolidColorBrush(border1);

            if (IcoExit?.Child is TextBlock exitGlyph)
                exitGlyph.Foreground = new SolidColorBrush(muted);

            _colActive   = Palette.C(p[5]);
            _colOpen     = Palette.C(p[6]);
            _colInactive = Palette.C(p[7]);
            _colHoverBg  = Palette.C(p[3]);

            RefreshColors();
        }

        private void RefreshColors()
        {
            if (_nav == null) return;
            foreach (var n in _nav)
            {
                if (n.Glyph == null) continue;
                bool active = n.Ico == _activeIco;
                bool open   = n.Win?.IsVisible == true;
                n.Ico.Background   = Brushes.Transparent;
                n.Glyph.Foreground = new SolidColorBrush(active ? _colActive : open ? _colOpen : _colInactive);
            }
        }

        // ── Expand / Collapse with smooth animations ──────────────────────────
        private void Sidebar_Enter(object s, MouseEventArgs e) { if (!_expanded) Expand(); }
        private void Sidebar_Leave(object s, MouseEventArgs e) { if (_expanded) Collapse(); }

        private void Expand()
        {
            _expanded = true;
            AnimW(18, 68, 200);
            Fade(DotsPanel,  1, 0,  90, 0);
            Fade(IconsPanel, 0, 1, 180, 80);
        }

        private void Collapse()
        {
            _expanded = false;
            AnimW(68, 18, 180);
            Fade(IconsPanel, 1, 0, 100, 0);
            Fade(DotsPanel,  0, 1, 160, 100);
        }

        private void AnimW(double from, double to, int ms)
        {
            var da = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = new CubicEase
                {
                    EasingMode = to > from ? EasingMode.EaseOut : EasingMode.EaseIn
                }
            };
            BeginAnimation(WidthProperty, da);
        }

        private static void Fade(UIElement el, double from, double to, int ms, int delay)
        {
            var da = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            if (delay > 0) da.BeginTime = TimeSpan.FromMilliseconds(delay);
            el.BeginAnimation(UIElement.OpacityProperty, da);
        }

        // ── Icon hover — scale up with BackEase bounce ────────────────────────
        private void Ico_Enter(object s, MouseEventArgs e)
        {
            if (s is not Border b) return;
            b.Background = new SolidColorBrush(_colHoverBg);

            // Animated background border-radius pulse
            var glyphTb = b.Child as TextBlock;
            if (glyphTb?.RenderTransform is ScaleTransform st)
            {
                var anim = new DoubleAnimation(1.0, 1.22, TimeSpan.FromMilliseconds(140))
                    { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, anim.Clone());
            }
            if (glyphTb != null)
                glyphTb.Foreground = new SolidColorBrush(_colOpen);
        }

        private void Ico_Leave(object s, MouseEventArgs e)
        {
            if (s is not Border b) return;
            b.Background = Brushes.Transparent;

            var glyphTb = b.Child as TextBlock;
            if (glyphTb?.RenderTransform is ScaleTransform st)
            {
                var anim = new DoubleAnimation(1.22, 1.0, TimeSpan.FromMilliseconds(120))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, anim.Clone());
            }
            // Let RefreshColors restore correct color
            RefreshColors();
        }

        private void Ico_ExitEnter(object s, MouseEventArgs e)
        {
            IcoExit.Background = new SolidColorBrush(ColExitHover);
            if (IcoExit.Child is TextBlock tb)
            {
                tb.Foreground = new SolidColorBrush(Palette.C("#FF6060"));
                if (tb.RenderTransform is ScaleTransform st)
                {
                    var a = new DoubleAnimation(1.0, 1.18, TimeSpan.FromMilliseconds(120))
                        { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 } };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, a.Clone());
                }
            }
        }

        private void Ico_ExitLeave(object s, MouseEventArgs e)
        {
            IcoExit.Background = Brushes.Transparent;
            if (IcoExit.Child is TextBlock tb)
            {
                tb.Foreground = new SolidColorBrush(_colInactive);
                if (tb.RenderTransform is ScaleTransform st)
                {
                    var a = new DoubleAnimation(1.18, 1.0, TimeSpan.FromMilliseconds(120))
                        { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                    st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                    st.BeginAnimation(ScaleTransform.ScaleYProperty, a.Clone());
                }
            }
        }

        private void Toggle(int idx)
        {
            _activeIco = _nav[idx].Ico;
            _nav[idx].Win.Toggle();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                new Action(RefreshColors));
        }

        private void Ico_Home(object s, MouseButtonEventArgs e)     => Toggle(0);
        private void Ico_Editor(object s, MouseButtonEventArgs e)   => Toggle(1);
        private void Ico_Hub(object s, MouseButtonEventArgs e)      => Toggle(2);
        private void Ico_Clients(object s, MouseButtonEventArgs e)
        {
            WindowManager.ClientManager.Refresh();
            Toggle(3);
        }
        private void Ico_Settings(object s, MouseButtonEventArgs e) => Toggle(4);
        private void Ico_Exit(object s, MouseButtonEventArgs e)     => WindowManager.Shutdown();
    }
}
