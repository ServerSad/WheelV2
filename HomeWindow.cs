#nullable disable
using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WheelExec
{
    public class HomeWindow : BaseFloatWindow
    {
        private TextBlock _clientTxt, _hintTxt;
        private SolidColorBrush _clientFg;

        public HomeWindow()
        {
            Title  = "Home — Wheel Exec";
            Width  = 520;
            Height = 380;

            var wa = SystemParameters.WorkArea;
            Left = wa.Left + 90;
            Top  = wa.Top  + (wa.Height - Height) / 2;

            BuildContent();
        }

        private void BuildContent()
        {
            var root = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };

            // Hero
            root.Children.Add(new TextBlock
            {
                Text       = "Welcome back :D",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize   = 20,
                FontWeight = FontWeights.Light,
                Foreground = new SolidColorBrush(Palette.TxSecond),
                Margin     = new Thickness(0, 0, 0, 3),
            });
            root.Children.Add(new TextBlock
            {
                Text       = "Wheel Exec Remake",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize   = 11,
                Foreground = new SolidColorBrush(Palette.TxMuted),
                Margin     = new Thickness(0, 0, 0, 20),
            });

            // Quick action cards row
            var cardsGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition());
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition());
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            cardsGrid.ColumnDefinitions.Add(new ColumnDefinition());

            cardsGrid.Children.Add(MakeQuickCard("", "#4B7BFF", "Inject",      "Attach to Roblox",   0, (s,e) => DoInject()));
            var c2 = MakeQuickCard("", "#34D399", "Execute",   "Run current script", 2, (s,e) => WindowManager.Editor.AnimateShow());
            Grid.SetColumn(c2, 2); cardsGrid.Children.Add(c2);
            var c3 = MakeQuickCard("", "#A78BFA", "Script Hub", "Browse ScriptBlox", 4, (s,e) => WindowManager.Hub.AnimateShow());
            Grid.SetColumn(c3, 4); cardsGrid.Children.Add(c3);
            root.Children.Add(cardsGrid);

            // Client info bar
            var infoCard = new Grid();
            infoCard.ColumnDefinitions.Add(new ColumnDefinition());
            infoCard.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var infoLeft = new StackPanel();
            _clientFg  = new SolidColorBrush(Palette.TxMuted);
            _clientTxt = new TextBlock
            {
                Text       = "No clients connected",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize   = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = _clientFg,
            };
            _hintTxt = new TextBlock
            {
                Text       = "Launch Roblox and inject to begin",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize   = 10,
                Foreground = new SolidColorBrush(Palette.TxMuted),
                Margin     = new Thickness(0, 2, 0, 0),
            };
            infoLeft.Children.Add(_clientTxt);
            infoLeft.Children.Add(_hintTxt);

            var injBtn = MakeAccentBtn("Inject Now", (s, e) => DoInject());
            Grid.SetColumn(injBtn, 1);

            infoCard.Children.Add(infoLeft);
            infoCard.Children.Add(injBtn);

            root.Children.Add(MakeCard(infoCard));

            ContentArea.Children.Add(root);
        }

        private Border MakeQuickCard(string icon, string iconColor, string title, string sub, int col, MouseButtonEventHandler click)
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text       = icon,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize   = 18,
                Foreground = new SolidColorBrush(Palette.C(iconColor)),
                Margin     = new Thickness(0, 0, 0, 8),
            });
            sp.Children.Add(new TextBlock
            {
                Text       = title,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold,
                FontSize   = 12,
                Foreground = new SolidColorBrush(Palette.TxSecond),
                Margin     = new Thickness(0, 0, 0, 2),
            });
            sp.Children.Add(new TextBlock
            {
                Text       = sub,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize   = 10,
                Foreground = new SolidColorBrush(Palette.TxMuted),
            });

            var card = new Border
            {
                CornerRadius    = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                Background      = new SolidColorBrush(Palette.BgPanel),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                Padding         = new Thickness(15, 14, 15, 14),
                Cursor          = Cursors.Hand,
                Child           = sp,
            };
            card.MouseLeftButtonUp += click;
            card.MouseEnter += (s, e) => card.BorderBrush = new SolidColorBrush(Palette.Border2);
            card.MouseLeave += (s, e) => card.BorderBrush = new SolidColorBrush(Palette.Border1);
            Grid.SetColumn(card, col);
            return card;
        }

        public async void DoInject()
        {
            try
            {
                var pids = await Task.Run(() => Cosmic.GetRobloxProcesses());
                if (pids.Count == 0) return;
                await Task.Run(() => Cosmic.Attach());
            }
            catch { }
        }

        public void OnConnected(int pid)
        {
            _clientFg.Color  = Palette.C("#34D399");
            _clientTxt.Text  = $"{Cosmic.ClientCount} client(s) connected";
            string name = WindowManager.GetClientName(pid);
            _hintTxt.Text    = $"{name} active";
            DiscordManager.SetClientCount(Cosmic.ClientCount);
        }

        public void OnUsernameResolved(int pid, string username)
        {
            // Update the hint text if this is the most recent client
            if (Cosmic.ClientCount > 0)
            {
                _hintTxt.Text = $"{username} active";
            }
        }

        public void OnDisconnected(int pid)
        {
            DiscordManager.SetClientCount(Cosmic.ClientCount);
            if (Cosmic.ClientCount == 0)
            {
                _clientFg.Color = Palette.C("#2E2E4A");
                _clientTxt.Text = "No clients connected";
                _hintTxt.Text   = "Launch Roblox and inject to begin";
            }
            else _clientTxt.Text = $"{Cosmic.ClientCount} client(s) connected";
        }

        public void RefreshTheme()
        {
            ApplyTheme();
            // Rebuild content area to pick up new palette
            ContentArea.Children.Clear();
            BuildContent();
        }
    }
}
