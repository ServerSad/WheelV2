#nullable disable
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Button   = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using TextBox  = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;

namespace WheelExec
{
    public class BaseFloatWindow : Window
    {
        protected Border     RootBorder;
        protected Grid       RootGrid;
        protected StackPanel ContentArea;

        private SolidColorBrush _rootBg, _rootBdr, _topBg, _topBdr;
        private Border           _innerClip;
        private Button          _pinBtn;

        public event Action<BaseFloatWindow, bool> VisibilityToggled;

        public BaseFloatWindow()
        {
            WindowStyle        = WindowStyle.None;
            AllowsTransparency = true;
            Background         = Brushes.Transparent;
            ResizeMode         = ResizeMode.CanResize;
            MinWidth           = 340;
            MinHeight          = 180;
            ShowInTaskbar      = false;
            Topmost            = WheelConfig.Current.AlwaysOnTop;

            BuildChrome();
            ThemeManager.ThemeChanged += () => Dispatcher.Invoke(ApplyTheme);
            IsVisibleChanged += (s, e) => VisibilityToggled?.Invoke(this, IsVisible);
        }

        public static void ApplyAlwaysOnTop(bool value)
        {
            WheelConfig.Current.AlwaysOnTop = value;
            WheelConfig.SaveAsync();
            foreach (Window w in Application.Current.Windows)
                w.Topmost = value;
        }

        private void BuildChrome()
        {
            _rootBg  = new SolidColorBrush(Palette.BgMain);
            _rootBdr = new SolidColorBrush(Palette.Border1);

            RootBorder = new Border
            {
                CornerRadius    = new CornerRadius(18),
                BorderThickness = new Thickness(0),
                Background      = Brushes.Transparent,
            };

            _innerClip = new Border
            {
                CornerRadius    = new CornerRadius(18),
                BorderThickness = new Thickness(1),
                Background      = _rootBg,
                BorderBrush     = _rootBdr,
                ClipToBounds    = true,
                Effect          = new DropShadowEffect
                {
                    Color       = Colors.Black,
                    Opacity     = 0.80,
                    BlurRadius  = 40,
                    ShadowDepth = 0,
                },
            };

            RootGrid = new Grid();
            RootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
            RootGrid.RowDefinitions.Add(new RowDefinition());

            var topbar = BuildTopbar();
            Grid.SetRow(topbar, 0);
            RootGrid.Children.Add(topbar);

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility   = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Background                    = Brushes.Transparent,
            };
            scroll.SetResourceReference(StyleProperty, "SlimScrollViewer");
            ContentArea    = new StackPanel();
            scroll.Content = ContentArea;
            Grid.SetRow(scroll, 1);
            RootGrid.Children.Add(scroll);

            _innerClip.Child = RootGrid;
            RootBorder.Child = _innerClip;
            Content          = RootBorder;

            // Initial transform for slide-in animation
            RootBorder.RenderTransformOrigin = new Point(0.5, 0.5);
            RootBorder.RenderTransform = new TransformGroup
            {
                Children = new TransformCollection
                {
                    new ScaleTransform(1, 1),
                    new TranslateTransform(0, 0),
                }
            };
        }

        private Border BuildTopbar()
        {
            _topBg  = new SolidColorBrush(Palette.BgPanel);
            _topBdr = new SolidColorBrush(Palette.Border1);

            var topbar = new Border
            {
                Background      = _topBg,
                BorderBrush     = _topBdr,
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius    = new CornerRadius(17, 17, 0, 0),
            };
            topbar.MouseLeftButtonDown += (s, e) => { if (e.ChangedButton == MouseButton.Left) DragMove(); };

            var grid = new Grid { Margin = new Thickness(14, 0, 8, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconStack = new StackPanel
            {
                Orientation       = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(0, 0, 12, 0),
            };
            iconStack.Children.Add(BuildWheelIcon(24));
            iconStack.Children.Add(new TextBlock
            {
                Text                = "•",
                FontSize            = 8,
                Foreground          = new SolidColorBrush(Palette.TxMuted),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin              = new Thickness(0, 1, 0, 0),
            });
            Grid.SetColumn(iconStack, 0);

            var titleBlock = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleTxt = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 14, FontWeight = FontWeights.Bold };
            var grad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            grad.GradientStops.Add(new GradientStop(Palette.TxPrimary, 0));
            grad.GradientStops.Add(new GradientStop(Palette.AccentHov, 0.5));
            grad.GradientStops.Add(new GradientStop(Palette.Accent, 1));
            titleTxt.Foreground = grad;
            titleTxt.Inlines.Add(new System.Windows.Documents.Run("Wheel") { FontWeight = FontWeights.Light });
            titleTxt.Inlines.Add(new System.Windows.Documents.Run("Exec"));
            titleBlock.Children.Add(titleTxt);

            var subRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 0) };
            var subTxt = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 9.5, Foreground = new SolidColorBrush(Palette.TxMuted) };
            subTxt.Inlines.Add(new System.Windows.Documents.Run("UI by "));
            subTxt.Inlines.Add(new System.Windows.Documents.Run("ServerSadzz") { FontStyle = FontStyles.Italic });
            subRow.Children.Add(subTxt);
            subRow.Children.Add(new Border
            {
                CornerRadius    = new CornerRadius(4),
                Padding         = new Thickness(5, 1, 5, 1),
                Margin          = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Background      = new SolidColorBrush(Palette.BgEditor),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                BorderThickness = new Thickness(1),
                Child           = new TextBlock { Text = "Cosmic API", FontFamily = new FontFamily("Segoe UI"), FontSize = 8, Foreground = new SolidColorBrush(Palette.TxMuted) },
            });
            titleBlock.Children.Add(subRow);
            Grid.SetColumn(titleBlock, 1);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };

            _pinBtn = MakeWinBtn("\uE840", false);
            _pinBtn.ToolTip = "Always on top";
            _pinBtn.Click += (s, e) => { ApplyAlwaysOnTop(!WheelConfig.Current.AlwaysOnTop); UpdatePinColor(); };
            UpdatePinColor();

            var minBtn  = MakeWinBtn("\uE949", false); minBtn.ToolTip  = "Minimize"; minBtn.Click  += (s, e) => AnimateHide();
            var hideBtn = MakeWinBtn("\uE8BB", true);  hideBtn.ToolTip = "Close";    hideBtn.Click += (s, e) => AnimateHide();

            btnRow.Children.Add(_pinBtn); btnRow.Children.Add(minBtn); btnRow.Children.Add(hideBtn);
            Grid.SetColumn(btnRow, 2);

            grid.Children.Add(iconStack); grid.Children.Add(titleBlock); grid.Children.Add(btnRow);
            topbar.Child = grid;
            return topbar;
        }

        private void UpdatePinColor()
        {
            if (_pinBtn == null) return;
            _pinBtn.Foreground = WheelConfig.Current.AlwaysOnTop
                ? new SolidColorBrush(Palette.Accent)
                : new SolidColorBrush(Palette.TxMuted);
        }

        private static Button MakeWinBtn(string glyph, bool isClose)
        {
            var btn = new Button
            {
                Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center },
                Cursor  = Cursors.Hand,
            };
            btn.SetResourceReference(StyleProperty, isClose ? "WinBtnClose" : "WinBtn");
            return btn;
        }

        public static UIElement BuildWheelIcon(double size)
        {
            var vb = new Viewbox { Width = size, Height = size };
            var canvas = new Canvas { Width = 48, Height = 48 };

            var ring = new Ellipse { Width = 46, Height = 46, Stroke = new SolidColorBrush(Palette.AccentDim), StrokeThickness = 2.5, Fill = Brushes.Transparent };
            Canvas.SetLeft(ring, 1); Canvas.SetTop(ring, 1); canvas.Children.Add(ring);

            var hg = new RadialGradientBrush();
            hg.GradientStops.Add(new GradientStop(Palette.AccentHov, 0));
            hg.GradientStops.Add(new GradientStop(Palette.AccentDim, 1));
            var hub = new Ellipse { Width = 14, Height = 14, Fill = hg };
            Canvas.SetLeft(hub, 17); Canvas.SetTop(hub, 17); canvas.Children.Add(hub);

            var dot = new Ellipse { Width = 5, Height = 5, Fill = new SolidColorBrush(Palette.TxPrimary) };
            Canvas.SetLeft(dot, 21.5); Canvas.SetTop(dot, 21.5); canvas.Children.Add(dot);

            void Spoke(double x1, double y1, double x2, double y2, bool bright)
            {
                var col = bright ? Palette.Accent : Palette.AccentDim;
                canvas.Children.Add(new Line { X1=x1,Y1=y1,X2=x2,Y2=y2, Stroke=new SolidColorBrush(col), StrokeThickness=bright?2.2:1.7, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round });
            }
            Spoke(24,2.5,24,17,true); Spoke(24,31,24,45.5,true);
            Spoke(2.5,24,17,24,true); Spoke(31,24,45.5,24,true);
            Spoke(8,8,17,17,false); Spoke(40,8,31,17,false);
            Spoke(8,40,17,31,false); Spoke(40,40,31,31,false);

            vb.Child = canvas;
            return vb;
        }

        // ── Smooth animate show — fade + scale up from 0.95 ──────────────────
        public void AnimateShow()
        {
            Show();
            Activate();
            Topmost = WheelConfig.Current.AlwaysOnTop;

            var tg = RootBorder.RenderTransform as TransformGroup;
            var scale = tg?.Children[0] as ScaleTransform;
            var trans = tg?.Children[1] as TranslateTransform;

            RootBorder.Opacity = 0;

            // Fade in
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            RootBorder.BeginAnimation(OpacityProperty, fade);

            // Scale up 0.96 → 1.0
            if (scale != null)
            {
                scale.ScaleX = 0.96; scale.ScaleY = 0.96;
                var sx = new DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(240))
                    { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 } };
                var sy = sx.Clone();
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
            }

            // Slide up 8px → 0
            if (trans != null)
            {
                trans.Y = 8;
                var ty = new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(240))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                trans.BeginAnimation(TranslateTransform.YProperty, ty);
            }
        }

        // ── Smooth animate hide — fade + scale down ───────────────────────────
        public void AnimateHide()
        {
            var tg    = RootBorder.RenderTransform as TransformGroup;
            var scale = tg?.Children[0] as ScaleTransform;
            var trans = tg?.Children[1] as TranslateTransform;

            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            fade.Completed += (_, _) => Hide();
            RootBorder.BeginAnimation(OpacityProperty, fade);

            if (scale != null)
            {
                var sx = new DoubleAnimation(1.0, 0.96, TimeSpan.FromMilliseconds(160))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, sx.Clone());
            }

            if (trans != null)
            {
                var ty = new DoubleAnimation(0, 6, TimeSpan.FromMilliseconds(160))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
                trans.BeginAnimation(TranslateTransform.YProperty, ty);
            }
        }

        public void Toggle() { if (IsVisible) AnimateHide(); else AnimateShow(); }

        protected virtual void ApplyTheme()
        {
            var p = ThemeManager.GetCurrentPalette();
            if (p == null || p.Length < 14) return;
            try
            {
                _rootBg.Color  = Palette.C(p[0]);
                _rootBdr.Color = Palette.C(p[3]);
                _topBg.Color   = Palette.C(p[1]);
                _topBdr.Color  = Palette.C(p[3]);
                if (_innerClip != null) _innerClip.Background = _rootBg;
            }
            catch { }
        }

        // ── Shared builders ───────────────────────────────────────────────────
        public static Button MakeAccentBtn(string label, RoutedEventHandler click)
        {
            var btn = new Button { Content = label, Cursor = Cursors.Hand };
            btn.SetResourceReference(StyleProperty, "AccentBtn");
            btn.Click += click;
            return btn;
        }

        public static Button MakeGhostBtn(string label, RoutedEventHandler click)
        {
            var btn = new Button { Content = label, Cursor = Cursors.Hand };
            btn.SetResourceReference(StyleProperty, "GhostBtn");
            btn.Click += click;
            return btn;
        }

        public static CheckBox MakeToggle(string label, bool isChecked, RoutedEventHandler changed)
        {
            var chk = new CheckBox { IsChecked = isChecked, Cursor = Cursors.Hand };
            chk.SetResourceReference(StyleProperty, "ToggleSwitch");
            chk.Content = new TextBlock { Text = label, FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Foreground = new SolidColorBrush(Palette.TxSecond) };
            if (changed != null) { chk.Checked += changed; chk.Unchecked += changed; }
            return chk;
        }

        public static TextBox MakeDarkInput(string text = "")
        {
            var tb = new TextBox { Text = text, Margin = new Thickness(0, 0, 0, 8) };
            tb.SetResourceReference(StyleProperty, "DarkInput");
            return tb;
        }

        public static ComboBox MakeDarkCombo()
        {
            var cb = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
            cb.SetResourceReference(StyleProperty, "DarkCombo");
            return cb;
        }

        public static Slider MakeDarkSlider(double min, double max, double val)
        {
            var sl = new Slider { Minimum = min, Maximum = max, Value = val, VerticalAlignment = VerticalAlignment.Center };
            sl.SetResourceReference(StyleProperty, "DarkSlider");
            return sl;
        }

        public static Border MakeCard(UIElement content)
            => new Border
            {
                CornerRadius    = new CornerRadius(11),
                BorderThickness = new Thickness(1),
                Background      = new SolidColorBrush(Palette.BgPanel),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                Padding         = new Thickness(14, 12, 14, 12),
                Margin          = new Thickness(0, 0, 0, 8),
                Child           = content,
            };

        public static TextBlock MakeLabel(string text, double size = 11, string hex = null)
            => new TextBlock
            {
                Text       = text,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize   = size,
                Foreground = new SolidColorBrush(hex != null ? Palette.C(hex) : Palette.TxMuted),
                Margin     = new Thickness(0, 0, 0, 4),
            };

        public static Border MakeSectionHeader(string title)
            => new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                Margin          = new Thickness(0, 10, 0, 10),
                Padding         = new Thickness(0, 0, 0, 6),
                Child           = new TextBlock
                {
                    Text       = title.ToUpper(),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize   = 9,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Palette.TxMuted),
                },
            };

        // ── Animated hover button helper ──────────────────────────────────────
        public static Button MakeIconBtn(string icon, string tooltip, RoutedEventHandler click)
        {
            var ico = new TextBlock
            {
                Text              = icon,
                FontFamily        = new FontFamily("Segoe MDL2 Assets"),
                FontSize          = 13,
                Foreground        = new SolidColorBrush(Palette.TxMuted),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var btn = new Button
            {
                Content         = ico,
                Background      = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Width           = 32, Height = 32,
                Cursor          = Cursors.Hand,
                ToolTip         = tooltip,
            };
            btn.MouseEnter += (s, e) =>
            {
                ico.Foreground = new SolidColorBrush(Palette.Accent);
                var a = new DoubleAnimation(1, 1.18, TimeSpan.FromMilliseconds(120)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 } };
                ico.RenderTransformOrigin = new Point(0.5, 0.5);
                ico.RenderTransform ??= new ScaleTransform(1, 1);
                (ico.RenderTransform as ScaleTransform)?.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                (ico.RenderTransform as ScaleTransform)?.BeginAnimation(ScaleTransform.ScaleYProperty, a.Clone());
            };
            btn.MouseLeave += (s, e) =>
            {
                ico.Foreground = new SolidColorBrush(Palette.TxMuted);
                var a = new DoubleAnimation(1.18, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                (ico.RenderTransform as ScaleTransform)?.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                (ico.RenderTransform as ScaleTransform)?.BeginAnimation(ScaleTransform.ScaleYProperty, a.Clone());
            };
            btn.Click += click;
            return btn;
        }
    }
}
