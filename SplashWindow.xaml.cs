#nullable disable
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Animation;

namespace WheelExec
{
    public partial class SplashWindow : Window
    {
        private double _barWidth = 0;   // rastreia largura atual da barra na UI thread

        public SplashWindow() => InitializeComponent();

        private async void Window_Loaded(object s, RoutedEventArgs e)
        {
            // ── Config & tema (UI thread) ────────────────────────────
            SettingsManager.Load();
            HotkeyManager.Load();
            WheelConfig.Load();

            var cfg = WheelConfig.Current;
            if (cfg.Theme == "Custom" && cfg.CustomThemePalette?.Length >= 14)
                ThemeManager.ApplyCustomPalette(cfg.CustomThemePalette);
            else
                ThemeManager.Apply(cfg.Theme switch
                {
                    "Purple"      => AppTheme.Purple,
                    "Crimson"     => AppTheme.Crimson,
                    "WhitePurple" => AppTheme.WhitePurple,
                    _             => AppTheme.Dark,
                });
            ThemeApplicator.ApplyToApp();

            // ── Spin (UI thread) ─────────────────────────────────────
            var spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(2))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            WheelRot.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, spin);

            // ── Fade-in inicial (UI thread) ──────────────────────────
            await Task.Delay(120);
            FadeIn(TitleLbl, 400);
            await Task.Delay(200);
            FadeIn(SubtitleLbl, 350);
            FadeIn(LoadTxt, 350);
            FadeIn(StepTxt, 350);
            await Task.Delay(200);

            // ── OnProgress: sempre volta para UI thread via Dispatcher.Invoke ──
            Cosmic.OnProgress += (step, total, msg) =>
            {
                // Pode vir de qualquer thread — usar Invoke (bloqueante é ok aqui, é rápido)
                Dispatcher.Invoke(() =>
                {
                    LoadTxt.Text = msg;
                    StepTxt.Text = $"{step} / {total}";

                    double target = 340.0 * step / total;
                    AnimateBar(target);
                });
            };

            // ── Setup roda em background, await retorna na UI thread ─
            // (sem ConfigureAwait(false) para garantir volta à UI thread)
            try { await Cosmic.Setup(); }
            catch { }

            // ── Tudo abaixo já está na UI thread ─────────────────────
            LoadTxt.Text = "Iniciando servidor…";
            StepTxt.Text = "";

            Cosmic.Initialize();

            AnimateBar(340);
            await Task.Delay(600);

            LoadTxt.Text = "Pronto!";
            StepTxt.Text = "";
            await Task.Delay(380);

            // ── Fade out & abrir janelas principais ──────────────────
            var fo = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(300))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
            };
            fo.Completed += (_, _) =>
            {
                var home          = new HomeWindow();
                var editor        = new EditorWindow();
                var hub           = new HubWindow();
                var settings      = new SettingsFloatWindow();
                var clientManager = new ClientManagerWindow();

                WindowManager.Init(home, editor, hub, settings, clientManager);

                var sidebar = new SidebarWindow();
                sidebar.Show();

                home.AnimateShow();
                Application.Current.MainWindow = home;
                Close();
            };
            BeginAnimation(OpacityProperty, fo);
        }

        // Anima a barra de progresso — DEVE ser chamado da UI thread
        private void AnimateBar(double target)
        {
            var anim = new DoubleAnimation(_barWidth, target, TimeSpan.FromMilliseconds(350))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            _barWidth = target;
            LoadBar.BeginAnimation(WidthProperty, anim);
        }

        private static void FadeIn(UIElement el, int ms)
        {
            var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            el.BeginAnimation(OpacityProperty, a);
        }
    }
}
