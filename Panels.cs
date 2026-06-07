#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using TextBox  = System.Windows.Controls.TextBox;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;

namespace WheelExec
{
    // ═══════════════════════════════════════════════════════════════════
    //   SHARED POPUP DROPDOWN — rounded, animated, theme-aware
    // ═══════════════════════════════════════════════════════════════════
    public static class PopupDropdown
    {
        public static Popup Show(UIElement anchor, UIElement content, PlacementMode placement = PlacementMode.Top)
        {
            var border = new Border
            {
                Background      = new SolidColorBrush(Palette.BgPanel),
                BorderBrush     = new SolidColorBrush(Palette.Border2),
                BorderThickness = new Thickness(1),
                CornerRadius    = new CornerRadius(12),
                Padding         = new Thickness(6),
                MinWidth        = 180,
                Effect          = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color       = Colors.Black,
                    Opacity     = 0.7,
                    BlurRadius  = 24,
                    ShadowDepth = 0,
                },
            };

            border.RenderTransformOrigin = new Point(0.5, 1.0);
            border.RenderTransform = new ScaleTransform(1, 0.85);
            border.Opacity = 0;
            border.Child   = content;

            var popup = new Popup
            {
                Child             = border,
                PlacementTarget   = anchor,
                Placement         = placement,
                StaysOpen         = false,
                AllowsTransparency= true,
                PopupAnimation    = PopupAnimation.None,
                IsOpen            = true,
            };

            // Animate in
            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            var scaleY = new DoubleAnimation(0.85, 1.0, TimeSpan.FromMilliseconds(180))
                { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.3 } };
            border.BeginAnimation(UIElement.OpacityProperty, fade);
            (border.RenderTransform as ScaleTransform)?.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);

            return popup;
        }

        public static Border MakeItem(string icon, string label, bool isSelected, Action onClick, bool useAccent = false)
        {
            var row = new Border
            {
                CornerRadius    = new CornerRadius(8),
                Background      = isSelected
                    ? new SolidColorBrush(ThemeApplicator.Lerp(Palette.BgPanel, Palette.Accent, 0.15f))
                    : Brushes.Transparent,
                Padding         = new Thickness(10, 7, 12, 7),
                Cursor          = Cursors.Hand,
                Margin          = new Thickness(0, 1, 0, 1),
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ico = new TextBlock
            {
                Text              = icon,
                FontFamily        = new FontFamily("Segoe MDL2 Assets"),
                FontSize          = 13,
                Foreground        = new SolidColorBrush(isSelected ? Palette.Accent : Palette.TxMuted),
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(0, 0, 8, 0),
            };
            var lbl = new TextBlock
            {
                Text              = label,
                FontFamily        = new FontFamily("Segoe UI"),
                FontSize          = 12,
                Foreground        = new SolidColorBrush(isSelected ? Palette.TxPrimary : Palette.TxSecond),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var chk = new TextBlock
            {
                Text              = isSelected ? "\uE73E" : "",
                FontFamily        = new FontFamily("Segoe MDL2 Assets"),
                FontSize          = 11,
                Foreground        = new SolidColorBrush(Palette.Accent),
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(8, 0, 0, 0),
            };

            Grid.SetColumn(lbl, 1);
            Grid.SetColumn(chk, 2);
            g.Children.Add(ico);
            g.Children.Add(lbl);
            g.Children.Add(chk);
            row.Child = g;

            row.MouseEnter += (s, e) =>
            {
                if (!isSelected)
                    row.Background = new SolidColorBrush(Palette.Border1);
            };
            row.MouseLeave += (s, e) =>
            {
                row.Background = isSelected
                    ? new SolidColorBrush(ThemeApplicator.Lerp(Palette.BgPanel, Palette.Accent, 0.15f))
                    : Brushes.Transparent;
            };
            row.MouseLeftButtonDown += (s, e) => onClick?.Invoke();
            return row;
        }
    }

    // ═══════════════════════════════════════════════════════════════════
    //   HUB WINDOW
    // ═══════════════════════════════════════════════════════════════════
    public class HubWindow : BaseFloatWindow
    {
        private TextBox      _searchBox;
        private WrapPanel    _grid;
        private ScrollViewer _gridScroll;
        private TextBlock    _pageTxt, _statusTxt;
        private int    _page = 1, _total = 1;
        private string _mode = "recent";
        private readonly HttpClient _http = new();

        public HubWindow()
        {
            Title  = "Script Hub — Wheel Exec";
            Width  = 720; Height = 540;
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + 120; Top = wa.Top + (wa.Height - Height) / 2;
            BuildContent();
        }

        private void BuildContent()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });

            var searchBar = new Border
            {
                Background      = new SolidColorBrush(Palette.BgMain),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding         = new Thickness(8),
            };
            var sg = new Grid();
            sg.ColumnDefinitions.Add(new ColumnDefinition());
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var inputWrap = new Border
            {
                Background        = new SolidColorBrush(Palette.BgEditor),
                BorderBrush       = new SolidColorBrush(Palette.Border1),
                BorderThickness   = new Thickness(1),
                CornerRadius      = new CornerRadius(8),
                Height            = 30,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var inputGrid = new Grid();
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition());
            inputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            inputGrid.Children.Add(new TextBlock
            {
                Text = "\uE721", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 12, Foreground = new SolidColorBrush(Palette.TxMuted),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0),
            });

            _searchBox = new TextBox
            {
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = new SolidColorBrush(Palette.TxSecond),
                CaretBrush = new SolidColorBrush(Palette.Accent),
                FontFamily = new FontFamily("Segoe UI"), FontSize = 12,
                Padding = new Thickness(2, 6, 4, 6), VerticalAlignment = VerticalAlignment.Center,
            };
            _searchBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { _mode = "search"; _page = 1; _ = Fetch(); } };
            Grid.SetColumn(_searchBox, 1);

            var clearBtn = new Button
            {
                Content = new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), Text = "\uE8BB", FontSize = 10, Foreground = new SolidColorBrush(Palette.TxMuted) },
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand, Padding = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            clearBtn.Click += (s, e) => { _searchBox.Text = ""; _searchBox.Focus(); };
            Grid.SetColumn(clearBtn, 2);
            inputGrid.Children.Add(_searchBox); inputGrid.Children.Add(clearBtn);
            inputWrap.Child = inputGrid; sg.Children.Add(inputWrap);

            var srchBtn = MakeAccentBtn("Search", (s, e) => { _mode = "search"; _page = 1; _ = Fetch(); });
            srchBtn.Margin = new Thickness(6, 0, 4, 0); srchBtn.Height = 30;
            Grid.SetColumn(srchBtn, 1);

            var recBtn = MakeGhostBtn("Recent", (s, e) => { _searchBox.Text = ""; _mode = "recent"; _page = 1; _ = Fetch(); });
            recBtn.Height = 30; Grid.SetColumn(recBtn, 2);

            var trendBtn = MakeGhostBtn("Trending", (s, e) => { _searchBox.Text = ""; _mode = "trending"; _page = 1; _ = Fetch(); });
            trendBtn.Height = 30; Grid.SetColumn(trendBtn, 3);

            sg.Children.Add(srchBtn); sg.Children.Add(recBtn); sg.Children.Add(trendBtn);
            searchBar.Child = sg; Grid.SetRow(searchBar, 0); root.Children.Add(searchBar);

            _gridScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            _gridScroll.SetResourceReference(StyleProperty, "SlimScrollViewer");
            _grid = new WrapPanel { Margin = new Thickness(8), Orientation = Orientation.Horizontal };
            _gridScroll.Content = _grid; Grid.SetRow(_gridScroll, 1); root.Children.Add(_gridScroll);

            var pagBar = new Border { Background = new SolidColorBrush(Palette.BgMain), BorderBrush = new SolidColorBrush(Palette.Border1), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(10, 0, 10, 0) };
            var pg = new Grid();
            pg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pg.ColumnDefinitions.Add(new ColumnDefinition());
            pg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            pg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var prevBtn = MakeGhostBtn("Prev", (s, e) => { if (_page > 1) { _page--; _ = Fetch(); } });
            _pageTxt = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Palette.TxMuted) };
            _statusTxt = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 9, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Palette.TxMuted), Margin = new Thickness(12, 0, 0, 0) };
            var nextBtn = MakeGhostBtn("Next", (s, e) => { if (_page < _total) { _page++; _ = Fetch(); } });

            Grid.SetColumn(_pageTxt, 1); Grid.SetColumn(_statusTxt, 2); Grid.SetColumn(nextBtn, 3);
            pg.Children.Add(prevBtn); pg.Children.Add(_pageTxt); pg.Children.Add(_statusTxt); pg.Children.Add(nextBtn);
            pagBar.Child = pg; Grid.SetRow(pagBar, 2); root.Children.Add(pagBar);

            RootGrid.RowDefinitions[1] = new RowDefinition();
            RootGrid.Children.Remove(RootGrid.Children[1]);
            Grid.SetRow(root, 1); RootGrid.Children.Add(root);
            Loaded += (s, e) => _ = Fetch();
        }

        private async Task Fetch()
        {
            _grid.Children.Clear();
            _grid.Children.Add(new TextBlock { Text = "Loading\u2026", FontFamily = new FontFamily("Segoe UI"), FontSize = 11, Foreground = new SolidColorBrush(Palette.TxMuted), Margin = new Thickness(16) });
            try
            {
                string url = _mode switch
                {
                    "search"   => string.IsNullOrWhiteSpace(_searchBox?.Text?.Trim())
                                    ? $"https://scriptblox.com/api/script/fetch?page={_page}&max=20&mode=free&sortBy=updatedAt&order=desc"
                                    : $"https://scriptblox.com/api/script/search?q={Uri.EscapeDataString(_searchBox.Text.Trim())}&page={_page}&max=20&mode=free&strict=true&sortBy=accuracy",
                    "trending" => "https://scriptblox.com/api/script/trending",
                    _          => $"https://scriptblox.com/api/script/fetch?page={_page}&max=20&mode=free&sortBy=updatedAt&order=desc",
                };
                using var res = await _http.GetAsync(url);
                if (!res.IsSuccessStatusCode) { ShowError($"HTTP {(int)res.StatusCode}"); return; }
                using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
                _grid.Children.Clear();
                if (doc.RootElement.TryGetProperty("message", out var errMsg)) { ShowError(errMsg.GetString()); return; }
                if (doc.RootElement.TryGetProperty("result", out var result) && result.TryGetProperty("scripts", out var scripts))
                {
                    if (_mode != "trending" && result.TryGetProperty("totalPages", out var tp))
                    { _total = Math.Max(1, tp.GetInt32()); _pageTxt.Text = $"Page {_page} / {_total}"; }
                    else if (_mode == "trending") _pageTxt.Text = "Trending";
                    int count = 0;
                    foreach (var sc in scripts.EnumerateArray()) { _grid.Children.Add(MakeScriptCard(sc)); count++; }
                    _statusTxt.Text = count == 0 ? "No results" : $"{count} scripts";
                    if (count == 0) _grid.Children.Add(new TextBlock { Text = "No scripts found", FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Foreground = new SolidColorBrush(Palette.TxMuted), Margin = new Thickness(20) });
                }
                else ShowError("Unexpected API response");
            }
            catch (Exception ex) { ShowError(ex.Message); }
        }

        private void ShowError(string msg)
        {
            _grid.Children.Clear();
            _grid.Children.Add(new TextBlock { Text = $"Error: {msg}", FontFamily = new FontFamily("Segoe UI"), FontSize = 11, Foreground = new SolidColorBrush(Palette.C("#FF5555")), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) });
        }

        private const double CardW = 162, CardH = 185;

        private Border MakeScriptCard(JsonElement sc)
        {
            string title = "", game = "", script = "", imageUrl = "";
            bool universal = false;
            try { title  = sc.GetProperty("title").GetString() ?? ""; } catch { }
            try { script = sc.GetProperty("script").GetString() ?? ""; } catch { }
            try { if (sc.TryGetProperty("isUniversal", out var iu)) universal = iu.GetBoolean(); } catch { }
            try { if (sc.TryGetProperty("game", out var gEl) && gEl.ValueKind == JsonValueKind.Object && gEl.TryGetProperty("name", out var gn)) game = gn.GetString() ?? ""; } catch { }
            if (string.IsNullOrEmpty(game)) universal = true;
            try
            {
                if (sc.TryGetProperty("image", out var imgEl) && imgEl.ValueKind == JsonValueKind.String)
                { var r = imgEl.GetString() ?? ""; if (r.StartsWith("//")) r = "https:" + r; else if (r.StartsWith("/")) r = "https://scriptblox.com" + r; if (r.StartsWith("http")) imageUrl = r; }
                if (string.IsNullOrEmpty(imageUrl) && sc.TryGetProperty("game", out var gE2) && gE2.ValueKind == JsonValueKind.Object && gE2.TryGetProperty("imageUrl", out var gi) && gi.ValueKind == JsonValueKind.String)
                { var r = gi.GetString() ?? ""; if (r.StartsWith("//")) r = "https:" + r; else if (r.StartsWith("/")) r = "https://scriptblox.com" + r; if (r.StartsWith("http")) imageUrl = r; }
            }
            catch { }

            var card = new Border { Width = CardW, Height = CardH, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Palette.Border1), Background = new SolidColorBrush(Palette.BgPanel), Margin = new Thickness(4), Cursor = Cursors.Hand, ClipToBounds = true };
            card.MouseEnter += (s, e) => { card.BorderBrush = new SolidColorBrush(Palette.Border2); card.Background = new SolidColorBrush(Palette.BgEditor); };
            card.MouseLeave += (s, e) => { card.BorderBrush = new SolidColorBrush(Palette.Border1); card.Background = new SolidColorBrush(Palette.BgPanel); };

            var stack = new Grid();
            stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(108) });
            stack.RowDefinitions.Add(new RowDefinition());
            stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });

            var thumb = new Border { Background = new SolidColorBrush(Palette.BgEditor), ClipToBounds = true };
            if (!string.IsNullOrEmpty(imageUrl))
            {
                var img = new Image { Stretch = Stretch.UniformToFill, Width = CardW, Height = 108 };
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit(); bmp.UriSource = new Uri(imageUrl, UriKind.Absolute); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.DecodePixelWidth = (int)CardW * 2; bmp.EndInit();
                    if (bmp.IsDownloading) { bmp.DownloadCompleted += (bs, be) => img.Dispatcher.Invoke(() => img.Source = bmp); bmp.DownloadFailed += (bs, be) => thumb.Dispatcher.Invoke(() => thumb.Child = MakeThumbPlaceholder(universal, game)); }
                    img.Source = bmp; thumb.Child = img;
                }
                catch { thumb.Child = MakeThumbPlaceholder(universal, game); }
            }
            else thumb.Child = MakeThumbPlaceholder(universal, game);
            Grid.SetRow(thumb, 0);

            var info = new StackPanel { Margin = new Thickness(9, 6, 9, 4) };
            info.Children.Add(new TextBlock { Text = title, FontFamily = new FontFamily("Segoe UI"), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Palette.TxSecond), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.Wrap });
            var pill = new Border { CornerRadius = new CornerRadius(4), Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 3, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Palette.BgEditor), BorderBrush = new SolidColorBrush(Palette.Border1), BorderThickness = new Thickness(1) };
            pill.Child = new TextBlock { Text = universal ? "Universal" : game, FontFamily = new FontFamily("Segoe UI"), FontSize = 9, Foreground = new SolidColorBrush(Palette.TxMuted) };
            info.Children.Add(pill);
            Grid.SetRow(info, 1);

            var btnRow = new Grid { Margin = new Thickness(6, 0, 6, 5) };
            btnRow.ColumnDefinitions.Add(new ColumnDefinition()); btnRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var localScript = script; var localTitle = title;

            // ScriptBlox returns script as a raw path like "rawscripts/abc.lua" — need to fetch actual content
            string rawUrl = "";
            try
            {
                if (sc.TryGetProperty("rawScript", out var rs) && rs.ValueKind == JsonValueKind.String)
                    rawUrl = rs.GetString() ?? "";
                if (string.IsNullOrEmpty(rawUrl) && !string.IsNullOrEmpty(localScript))
                {
                    // script field may be a relative slug path
                    if (!localScript.StartsWith("http") && !localScript.Contains("\n") && localScript.Length < 200)
                        rawUrl = localScript.StartsWith("/") ? $"https://rawscripts.net{localScript}" : $"https://rawscripts.net/raw/{localScript}";
                }
            }
            catch { }
            var localRawUrl = rawUrl;

            var copyBtn = MakeGhostBtn("Copy", async (s, e) =>
            {
                try
                {
                    string code = await ResolveScript(localScript, localRawUrl);
                    Clipboard.SetText(code);
                }
                catch { try { Clipboard.SetText(localScript); } catch { } }
            });
            copyBtn.Padding = new Thickness(8, 4, 8, 4); copyBtn.FontSize = 10;

            var openBtn = new Button { Content = "Open", Cursor = Cursors.Hand };
            openBtn.SetResourceReference(Button.StyleProperty, "AccentBtn");
            openBtn.Click += async (s, e) =>
            {
                openBtn.IsEnabled = false;
                try
                {
                    string code = await ResolveScript(localScript, localRawUrl);
                    var n = localTitle.Length > 24 ? localTitle[..24] + "\u2026" : localTitle;
                    WindowManager.Editor.AddTab(n, code);
                    WindowManager.Editor.AnimateShow();
                }
                catch { }
                finally { openBtn.IsEnabled = true; }
            };
            openBtn.Padding = new Thickness(8, 4, 8, 4); openBtn.FontSize = 10; Grid.SetColumn(openBtn, 1);
            btnRow.Children.Add(copyBtn); btnRow.Children.Add(openBtn); Grid.SetRow(btnRow, 2);

            stack.Children.Add(thumb); stack.Children.Add(info); stack.Children.Add(btnRow);
            card.Child = stack; return card;
        }

        private static Grid MakeThumbPlaceholder(bool universal, string game)
        {
            var g = new Grid { Background = new SolidColorBrush(Palette.BgEditor) };
            g.Children.Add(new TextBlock { Text = universal ? "UNIVERSAL" : (string.IsNullOrEmpty(game) ? "SCRIPT" : game.ToUpper()), FontFamily = new FontFamily("Segoe UI"), FontSize = 10, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Palette.TxMuted), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8, 0, 8, 0) });
            return g;
        }

        /// <summary>
        /// Resolves the actual Lua script content.
        /// ScriptBlox list endpoints return a raw path/slug, not the code itself.
        /// Try rawUrl first, then fall back to the script field if it looks like real code.
        /// </summary>
        private async Task<string> ResolveScript(string scriptField, string rawUrl)
        {
            // If the scriptField looks like actual Lua code (has newlines or common Lua keywords), use it directly
            bool looksLikeCode = scriptField.Contains('\n')
                || scriptField.Contains("local ")
                || scriptField.Contains("game.")
                || scriptField.Contains("function ")
                || scriptField.Contains("require(")
                || scriptField.Contains("loadstring(");

            if (looksLikeCode) return scriptField;

            // Try fetching from rawUrl
            if (!string.IsNullOrEmpty(rawUrl))
            {
                try
                {
                    var code = await _http.GetStringAsync(rawUrl);
                    if (!string.IsNullOrWhiteSpace(code)) return code;
                }
                catch { }
            }

            // Try building raw URL from slug patterns
            if (!string.IsNullOrEmpty(scriptField) && !scriptField.StartsWith("http"))
            {
                // Pattern: "Script Name-SLUG" or just a slug
                var candidates = new[]
                {
                    $"https://rawscripts.net/raw/{scriptField}",
                    $"https://rawscripts.net/{scriptField}",
                };
                foreach (var url in candidates)
                {
                    try
                    {
                        var code = await _http.GetStringAsync(url);
                        if (!string.IsNullOrWhiteSpace(code) && !code.TrimStart().StartsWith("<"))
                            return code;
                    }
                    catch { }
                }
            }

            // Fall back to whatever we have
            return string.IsNullOrEmpty(scriptField) ? "-- Script content unavailable" : scriptField;
        }

        public void RefreshTheme() { }
    }

    // ═══════════════════════════════════════════════════════════════════
    //   CLIENT MANAGER WINDOW — multi-select, theme-reactive
    // ═══════════════════════════════════════════════════════════════════
    public class ClientManagerWindow : BaseFloatWindow
    {
        private StackPanel _listPanel;
        private TextBlock  _emptyTxt;
        private TextBlock  _countTxt;

        private class ClientRow
        {
            public int    Pid;
            public string Username;
            public long   UserId;
            public bool   Selected;
            public Border Row;
            public Border SelIndicator;
            public TextBlock NameTb;
        }

        private readonly List<ClientRow> _rows = new();

        public ClientManagerWindow()
        {
            Title  = "Client Manager — Wheel Exec";
            Width  = 560; Height = 380;
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + 130; Top = wa.Top + (wa.Height - Height) / 2;
            BuildContent();
        }

        // Returns selected PIDs (empty = all)
        public List<int> GetSelectedPids()
        {
            var sel = _rows.Where(r => r.Selected).Select(r => r.Pid).ToList();
            return sel.Count > 0 ? sel : Cosmic.GetClients().Select(c => c.Pid).ToList();
        }

        private void BuildContent()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });

            // Header
            var hdr = new Border { Background = new SolidColorBrush(Palette.BgMain), BorderBrush = new SolidColorBrush(Palette.Border1), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(14, 0, 10, 0) };
            var hg  = new Grid();
            hg.Children.Add(new TextBlock { Text = "CLIENT MANAGER", FontFamily = new FontFamily("Consolas"), FontSize = 9, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Palette.TxMuted) });
            _countTxt = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Palette.TxMuted), HorizontalAlignment = HorizontalAlignment.Center };
            hg.Children.Add(_countTxt);
            var refreshBtn = MakeGhostBtn("Refresh", (s, e) => Refresh());
            refreshBtn.HorizontalAlignment = HorizontalAlignment.Right;
            hg.Children.Add(refreshBtn);
            hdr.Child = hg; Grid.SetRow(hdr, 0); root.Children.Add(hdr);

            // Column headers
            var colHdr = new Border { Background = new SolidColorBrush(Palette.BgPanel), BorderBrush = new SolidColorBrush(Palette.Border1), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(14, 0, 14, 0) };
            var cg = new Grid();
            cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(75) });
            cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(85) });
            cg.ColumnDefinitions.Add(new ColumnDefinition());
            cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });

            void ColLbl(string t, int c) { var tb = new TextBlock { Text = t, FontFamily = new FontFamily("Segoe UI"), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Palette.TxMuted), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(tb, c); cg.Children.Add(tb); }
            ColLbl("",        0);
            ColLbl("PID",     1);
            ColLbl("User ID", 2);
            ColLbl("Username",3);
            ColLbl("Action",  4);
            colHdr.Child = cg; Grid.SetRow(colHdr, 1); root.Children.Add(colHdr);

            // List
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            scroll.SetResourceReference(StyleProperty, "SlimScrollViewer");
            _listPanel = new StackPanel();
            _emptyTxt  = new TextBlock { Text = "No clients connected.\nInject into Roblox to see clients here.", FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Foreground = new SolidColorBrush(Palette.TxMuted), TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 40, 0, 0), TextWrapping = TextWrapping.Wrap };
            _listPanel.Children.Add(_emptyTxt);
            scroll.Content = _listPanel; Grid.SetRow(scroll, 2); root.Children.Add(scroll);

            // Bottom action bar
            var bar = new Border { Background = new SolidColorBrush(Palette.BgPanel), BorderBrush = new SolidColorBrush(Palette.Border1), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(14, 0, 14, 0) };
            var bg = new Grid();
            bg.ColumnDefinitions.Add(new ColumnDefinition());
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var selAllBtn  = MakeGhostBtn("Select All",  (s, e) => { foreach (var r in _rows) SetSelected(r, true);  UpdateCount(); });
            var selNoneBtn = MakeGhostBtn("Deselect All", (s, e) => { foreach (var r in _rows) SetSelected(r, false); UpdateCount(); });
            var killSelBtn = MakeAccentBtn("Kill Selected", (s, e) => KillSelected());

            selAllBtn.Margin  = new Thickness(0, 0, 6, 0);
            selNoneBtn.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(selAllBtn, 1); Grid.SetColumn(selNoneBtn, 2); Grid.SetColumn(killSelBtn, 3);
            bg.Children.Add(selAllBtn); bg.Children.Add(selNoneBtn); bg.Children.Add(killSelBtn);
            bar.Child = bg; Grid.SetRow(bar, 3); root.Children.Add(bar);

            RootGrid.RowDefinitions[1] = new RowDefinition();
            RootGrid.Children.Remove(RootGrid.Children[1]);
            Grid.SetRow(root, 1); RootGrid.Children.Add(root);
        }

        private void SetSelected(ClientRow cr, bool sel)
        {
            cr.Selected = sel;
            cr.Row.Background = sel
                ? new SolidColorBrush(ThemeApplicator.Lerp(Palette.BgPanel, Palette.Accent, 0.12f))
                : Brushes.Transparent;
            cr.SelIndicator.Background = new SolidColorBrush(sel ? Palette.Accent : Palette.Border1);
        }

        private void UpdateCount()
        {
            int sel = _rows.Count(r => r.Selected);
            _countTxt.Text = sel > 0 ? $"{sel} selected / {_rows.Count} total" : $"{_rows.Count} client(s)";
        }

        private void KillSelected()
        {
            var toKill = _rows.Where(r => r.Selected).Select(r => r.Pid).ToList();
            if (toKill.Count == 0) toKill = _rows.Select(r => r.Pid).ToList();
            foreach (var pid in toKill) Cosmic.KillClient(pid);
            Refresh();
        }

        public void Refresh()
        {
            _rows.Clear(); _listPanel.Children.Clear();
            var clients = Cosmic.GetClients();
            if (clients.Count == 0) { _listPanel.Children.Add(_emptyTxt); _countTxt.Text = ""; return; }
            foreach (var client in clients)
            { var cr = BuildRow(client.Pid, client.UserId, WindowManager.GetClientName(client.Pid)); _rows.Add(cr); _listPanel.Children.Add(cr.Row); }
            UpdateCount();
        }

        private ClientRow BuildRow(int pid, long userId, string username)
        {
            var cr = new ClientRow { Pid = pid, UserId = userId, Username = username };

            var rowBorder = new Border { Background = Brushes.Transparent, BorderBrush = new SolidColorBrush(Palette.Border1), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(14, 8, 14, 8), Cursor = Cursors.Hand };

            var selIndicator = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Palette.Border1), Margin = new Thickness(0, 3, 8, 3) };
            cr.SelIndicator = selIndicator;

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(75) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(85) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });

            g.Children.Add(selIndicator);

            TextBlock Cell(string t, int col, bool accent = false)
            { var tb = new TextBlock { Text = t, FontFamily = new FontFamily("Consolas"), FontSize = 11, Foreground = new SolidColorBrush(accent ? Palette.Accent : Palette.TxSecond), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }; Grid.SetColumn(tb, col); return tb; }

            var nameTb = Cell(username, 3);
            cr.NameTb = nameTb;
            g.Children.Add(Cell(pid.ToString(), 1, true));
            g.Children.Add(Cell(userId > 0 ? userId.ToString() : "—", 2));
            g.Children.Add(nameTb);

            var killBtn = MakeGhostBtn("Kill", (s, e) => { Cosmic.KillClient(pid); Refresh(); });
            killBtn.Padding = new Thickness(8, 3, 8, 3); killBtn.FontSize = 10;
            Grid.SetColumn(killBtn, 4); g.Children.Add(killBtn);

            rowBorder.Child = g; cr.Row = rowBorder;

            // Click = toggle selection
            rowBorder.MouseLeftButtonDown += (s, e) => { SetSelected(cr, !cr.Selected); UpdateCount(); };
            rowBorder.MouseEnter += (s, e) => { if (!cr.Selected) rowBorder.Background = new SolidColorBrush(Palette.BgPanel); };
            rowBorder.MouseLeave += (s, e) => { rowBorder.Background = cr.Selected ? new SolidColorBrush(ThemeApplicator.Lerp(Palette.BgPanel, Palette.Accent, 0.12f)) : Brushes.Transparent; };
            return cr;
        }

        public void OnConnected(int pid)    { if (IsVisible) Refresh(); }
        public void OnDisconnected(int pid) { if (IsVisible) Refresh(); }
        public void OnUsernameResolved(int pid, string username)
        {
            if (!IsVisible) return;
            var cr = _rows.FirstOrDefault(r => r.Pid == pid);
            if (cr == null) { Refresh(); return; }
            cr.Username = username;
            if (cr.NameTb != null) cr.NameTb.Text = username;
        }
        public void RefreshTheme() { }
    }

    // ═══════════════════════════════════════════════════════════════════
    //   SETTINGS WINDOW — auto-save on every change
    // ═══════════════════════════════════════════════════════════════════
    public class SettingsFloatWindow : BaseFloatWindow
    {
        private CheckBox _chkAlwaysOnTop, _chkAutoInject, _chkAutoSave;
        private ComboBox _autoSaveFolder;
        private TextBox  _autoSaveCustomPath, _autoSaveFileName;
        private StackPanel _customPathPanel;
        private TextBox  _bgSource;
        private CheckBox _chkBgEnabled, _chkBgBlur;
        private CheckBox _chkConsoleRedir;
        private TextBox  _consoleFilter;
        private CheckBox _chkDiscordRpc, _chkDiscordCustom;
        private TextBox  _discordL1, _discordL2;

        private bool _suppressSave;

        public SettingsFloatWindow()
        {
            Title  = "Settings — Wheel Exec";
            Width  = 460; Height = 560;
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + 160; Top = wa.Top + (wa.Height - Height) / 2;
            BuildContent();
        }

        private void AutoSave(object s = null, RoutedEventArgs e = null)
        {
            if (_suppressSave) return;
            ApplyCurrentState();
        }

        private void BuildContent()
        {
            var tabs = new TabControl { Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
            tabs.SetResourceReference(StyleProperty, "DarkTabControl");

            tabs.Items.Add(MakeTab("General",  BuildGeneralPanel()));
            tabs.Items.Add(MakeTab("Editor",   BuildEditorPanel()));
            tabs.Items.Add(MakeTab("Themes",   BuildThemesPanel()));
            tabs.Items.Add(MakeTab("Discord",  BuildDiscordPanel()));
            tabs.Items.Add(MakeTab("Hotkeys",  BuildHotkeysPanel()));

            var statusBorder = new Border { Background = new SolidColorBrush(Palette.BgPanel), BorderBrush = new SolidColorBrush(Palette.Border1), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(14, 6, 14, 6) };
            var statusTb = new TextBlock { Text = "Changes save automatically", FontFamily = new FontFamily("Segoe UI"), FontSize = 10, Foreground = new SolidColorBrush(Palette.TxMuted), VerticalAlignment = VerticalAlignment.Center };
            statusBorder.Child = statusTb;

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(tabs, 0); Grid.SetRow(statusBorder, 1);
            root.Children.Add(tabs); root.Children.Add(statusBorder);

            RootGrid.RowDefinitions[1] = new RowDefinition();
            RootGrid.Children.Remove(RootGrid.Children[1]);
            Grid.SetRow(root, 1); RootGrid.Children.Add(root);
        }

        private static TabItem MakeTab(string header, UIElement content)
        {
            var item = new TabItem();
            item.SetResourceReference(StyleProperty, "DarkTabItem");
            item.Header  = header;
            item.Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = content };
            return item;
        }

        // ── General ──────────────────────────────────────────────────────────
        private StackPanel BuildGeneralPanel()
        {
            var sp = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            sp.Children.Add(MakeSectionHeader("Behaviour"));

            _chkAlwaysOnTop = MakeToggle("Always on top",                WheelConfig.Current.AlwaysOnTop, (s, e) => { ApplyAlwaysOnTop(((CheckBox)s).IsChecked == true); AutoSave(); });
            _chkAutoInject  = MakeToggle("Auto-inject when Roblox opens", WheelConfig.Current.AutoInject,  AutoSave);
            sp.Children.Add(_chkAlwaysOnTop); sp.Children.Add(_chkAutoInject);

            sp.Children.Add(MakeSectionHeader("Auto-Save"));
            _chkAutoSave = MakeToggle("Enable auto-save", WheelConfig.Current.AutoSave, AutoSave);
            sp.Children.Add(_chkAutoSave);
            sp.Children.Add(MakeLabel("Save location:"));
            _autoSaveFolder = MakeDarkCombo();
            foreach (var item in new[] { "Scripts", "Workspace", "AutoExec", "Custom\u2026" }) _autoSaveFolder.Items.Add(item);
            _autoSaveFolder.SelectedItem = WheelConfig.Current.AutoSaveFolder ?? "Scripts";
            _autoSaveFolder.SelectionChanged += (s, e) =>
            {
                _customPathPanel.Visibility = _autoSaveFolder.SelectedItem?.ToString() == "Custom\u2026" ? Visibility.Visible : Visibility.Collapsed;
                AutoSave();
            };
            sp.Children.Add(_autoSaveFolder);

            _customPathPanel = new StackPanel { Visibility = WheelConfig.Current.AutoSaveFolder == "Custom\u2026" ? Visibility.Visible : Visibility.Collapsed };
            _customPathPanel.Children.Add(MakeLabel("Custom path:"));
            _autoSaveCustomPath = MakeDarkInput(WheelConfig.Current.AutoSaveCustomPath ?? "");
            _autoSaveCustomPath.TextChanged += AutoSave;
            _customPathPanel.Children.Add(_autoSaveCustomPath);
            sp.Children.Add(_customPathPanel);

            sp.Children.Add(MakeLabel("File name:"));
            _autoSaveFileName = MakeDarkInput(WheelConfig.Current.AutoSaveFileName ?? "autosave.lua");
            _autoSaveFileName.TextChanged += AutoSave;
            sp.Children.Add(_autoSaveFileName);
            return sp;
        }

        // ── Editor ───────────────────────────────────────────────────────────
        private StackPanel BuildEditorPanel()
        {
            var sp = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            sp.Children.Add(MakeSectionHeader("Custom Background"));
            _chkBgEnabled = MakeToggle("Enable custom background", WheelConfig.Current.EditorBgEnabled, AutoSave);
            _chkBgBlur    = MakeToggle("Blur effect",              WheelConfig.Current.EditorBgBlur,    AutoSave);
            sp.Children.Add(_chkBgEnabled); sp.Children.Add(_chkBgBlur);
            sp.Children.Add(MakeLabel("Image / GIF / Video — URL or local path:"));
            _bgSource = MakeDarkInput(WheelConfig.Current.EditorBgSource ?? "");
            _bgSource.TextChanged += AutoSave;
            sp.Children.Add(_bgSource);

            var browseRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            var browseBtn = MakeGhostBtn("Browse File", (s, e) =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images & Video|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.mp4;*.webm;*.mov;*.avi|All files|*.*", Title = "Select background" };
                if (dlg.ShowDialog() == true) _bgSource.Text = dlg.FileName;
            });
            var clearBgBtn = MakeGhostBtn("Clear", (s, e) => { _bgSource.Text = ""; _chkBgEnabled.IsChecked = false; if (WindowManager.Editor != null) WindowManager.Editor.ClearBackground(); });
            clearBgBtn.Margin = new Thickness(6, 0, 0, 0);
            browseRow.Children.Add(browseBtn); browseRow.Children.Add(clearBgBtn);
            sp.Children.Add(browseRow);

            sp.Children.Add(MakeSectionHeader("Preview"));
            sp.Children.Add(MakeAccentBtn("Apply & Preview", (s, e) =>
            {
                var src = _bgSource.Text.Trim(); var blur = _chkBgBlur.IsChecked == true;
                if (!string.IsNullOrWhiteSpace(src) && WindowManager.Editor != null) WindowManager.Editor.ApplyBackground(src, blur);
            }));
            return sp;
        }

        // ── Themes ───────────────────────────────────────────────────────────
        private StackPanel BuildThemesPanel()
        {
            var sp = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            sp.Children.Add(MakeSectionHeader("Preset Themes"));

            var presets = new (string Label, AppTheme Theme)[]
            {
                ("Dark",         AppTheme.Dark),
                ("Purple",       AppTheme.Purple),
                ("Crimson",      AppTheme.Crimson),
                ("White Purple", AppTheme.WhitePurple),
            };
            foreach (var (label, theme) in presets)
            {
                var t = theme; var pal = ThemeManager.GetPalette(t);
                sp.Children.Add(BuildThemePresetRow(label, pal, () => { WheelConfig.Current.Theme = t.ToString(); WheelConfig.Save(); ThemeManager.Apply(t); }));
            }

            sp.Children.Add(MakeSectionHeader("Custom Theme"));
            sp.Children.Add(BuildCustomPaletteEditor());
            return sp;
        }

        private static Border BuildThemePresetRow(string label, string[] pal, Action apply)
        {
            var row = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Palette.Border1), Background = new SolidColorBrush(Palette.BgPanel), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 6), Cursor = Cursors.Hand };
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = label, FontFamily = new FontFamily("Segoe UI"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Palette.C(pal[5])) });
            var swatches = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            foreach (var hex in new[] { pal[0], pal[3], pal[8], pal[5], pal[7] })
                swatches.Children.Add(new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Palette.C(hex)), Margin = new Thickness(0, 0, 4, 0), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)) });
            left.Children.Add(swatches); g.Children.Add(left);

            var applyBtn = MakeAccentBtn("Apply", (s, e) => apply()); Grid.SetColumn(applyBtn, 1); g.Children.Add(applyBtn);
            row.Child = g;
            row.MouseEnter += (s, e) => row.BorderBrush = new SolidColorBrush(Palette.Border2);
            row.MouseLeave += (s, e) => row.BorderBrush = new SolidColorBrush(Palette.Border1);
            return row;
        }

        private UIElement BuildCustomPaletteEditor()
        {
            var wrap = new StackPanel();
            var cfg  = WheelConfig.Current;
            if (cfg.CustomThemePalette == null || cfg.CustomThemePalette.Length < 14)
                cfg.CustomThemePalette = ThemeManager.GetPalette(AppTheme.Dark).ToArray();

            var labels = new[] { "Background Main","Background Panel","Background Editor","Border 1","Border 2","Text Primary","Text Secondary","Text Muted","Accent","Accent Hover","Accent Dim","Tab Active","Tab Inactive","Line Numbers" };
            for (int i = 0; i < 14; i++)
            {
                int idx = i;
                wrap.Children.Add(BuildColorRow(labels[idx], cfg.CustomThemePalette[idx], hex =>
                {
                    cfg.CustomThemePalette[idx] = hex;
                    WheelConfig.SaveAsync();
                }));
            }

            var applyRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            applyRow.Children.Add(MakeAccentBtn("Apply Custom Theme", (s, e) => { ThemeManager.ApplyCustomPalette(cfg.CustomThemePalette); WheelConfig.Current.Theme = "Custom"; WheelConfig.Save(); }));
            wrap.Children.Add(applyRow);
            return wrap;
        }

        private static Border BuildColorRow(string label, string initialHex, Action<string> onChanged)
        {
            var row = new Border { Padding = new Thickness(0, 3, 0, 3) };
            var g   = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });

            var lbl    = new TextBlock { Text = label, FontFamily = new FontFamily("Segoe UI"), FontSize = 11, Foreground = new SolidColorBrush(Palette.TxSecond), VerticalAlignment = VerticalAlignment.Center };
            var swatch = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Palette.Border2), Background = new SolidColorBrush(Palette.C(initialHex)), Cursor = Cursors.Hand, Margin = new Thickness(8, 0, 6, 0) };
            var hexBox = new TextBox { Text = initialHex, FontFamily = new FontFamily("Consolas"), FontSize = 10, Background = new SolidColorBrush(Palette.BgEditor), Foreground = new SolidColorBrush(Palette.TxSecond), BorderBrush = new SolidColorBrush(Palette.Border1), BorderThickness = new Thickness(1), Padding = new Thickness(4, 2, 4, 2), VerticalAlignment = VerticalAlignment.Center, MaxLength = 9 };

            void Apply(string hex) { try { swatch.Background = new SolidColorBrush(Palette.C(hex)); onChanged(hex); } catch { } }
            hexBox.TextChanged += (s, e) => { var t = hexBox.Text.Trim(); if (t.Length == 7 && t.StartsWith("#")) Apply(t); };
            swatch.MouseLeftButtonDown += (s, e) =>
            {
                var picked = ShowColorPicker(hexBox.Text.Trim());
                if (picked != null) { hexBox.Text = picked; Apply(picked); }
            };
            Grid.SetColumn(swatch, 1); Grid.SetColumn(hexBox, 2);
            g.Children.Add(lbl); g.Children.Add(swatch); g.Children.Add(hexBox);
            row.Child = g; return row;
        }

        private static string ShowColorPicker(string currentHex)
        {
            // WPF-only color input dialog (no WinForms dependency)
            try
            {
                var win = new Window
                {
                    Title               = "Pick Color",
                    Width               = 280,
                    Height              = 130,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    ResizeMode          = ResizeMode.NoResize,
                    WindowStyle         = WindowStyle.ToolWindow,
                    Background          = new SolidColorBrush(Palette.BgPanel),
                };

                var sp = new StackPanel { Margin = new Thickness(16) };
                sp.Children.Add(new TextBlock
                {
                    Text       = "Enter hex color (e.g. #FF0080):",
                    Foreground = new SolidColorBrush(Palette.TxSecond),
                    Margin     = new Thickness(0, 0, 0, 8),
                });

                var tb = new TextBox
                {
                    Text       = currentHex,
                    Background = new SolidColorBrush(Palette.BgEditor),
                    Foreground = new SolidColorBrush(Palette.TxPrimary),
                    BorderBrush = new SolidColorBrush(Palette.Border1),
                    Padding    = new Thickness(6, 4, 6, 4),
                    Margin     = new Thickness(0, 0, 0, 12),
                };
                sp.Children.Add(tb);

                var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                var okBtn  = new Button { Content = "OK",     Width = 64, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
                var cxBtn  = new Button { Content = "Cancel", Width = 64, IsCancel = true };
                btnRow.Children.Add(okBtn);
                btnRow.Children.Add(cxBtn);
                sp.Children.Add(btnRow);
                win.Content = sp;

                bool confirmed = false;
                okBtn.Click += (_, _) => { confirmed = true; win.Close(); };
                cxBtn.Click += (_, _) => win.Close();
                win.ShowDialog();

                if (confirmed)
                {
                    var hex = tb.Text.Trim();
                    if (hex.Length == 7 && hex.StartsWith("#")) return hex;
                    if (hex.Length == 6 && !hex.StartsWith("#")) return "#" + hex;
                }
            }
            catch { }
            return null;
        }

        // ── Console ──────────────────────────────────────────────────────────
        private StackPanel BuildConsolePanel()
        {
            var sp = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            sp.Children.Add(MakeSectionHeader("Console Redirect"));
            _chkConsoleRedir = MakeToggle("Enable console redirect", WheelConfig.Current.ConsoleRedir, AutoSave);
            sp.Children.Add(_chkConsoleRedir);
            sp.Children.Add(MakeLabel("Output filter:"));
            _consoleFilter = MakeDarkInput(WheelConfig.Current.ConsoleFilter ?? "MESSAGE_OUTPUT");
            _consoleFilter.ToolTip    = "MESSAGE_NONE | MESSAGE_OUTPUT | MESSAGE_WARN | MESSAGE_ERROR";
            _consoleFilter.TextChanged += AutoSave;
            sp.Children.Add(_consoleFilter);
            return sp;
        }

        // ── Discord ──────────────────────────────────────────────────────────
        private StackPanel BuildDiscordPanel()
        {
            var sp = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            sp.Children.Add(MakeSectionHeader("Discord Rich Presence"));
            _chkDiscordRpc    = MakeToggle("Enable Rich Presence",  WheelConfig.Current.DiscordRpc,    AutoSave);
            _chkDiscordCustom = MakeToggle("Use custom status text", WheelConfig.Current.DiscordCustom, AutoSave);
            sp.Children.Add(_chkDiscordRpc); sp.Children.Add(_chkDiscordCustom);
            sp.Children.Add(MakeLabel("Details:"));
            _discordL1 = MakeDarkInput(WheelConfig.Current.DiscordCustomLine1 ?? "");
            _discordL1.TextChanged += AutoSave;
            sp.Children.Add(_discordL1);
            sp.Children.Add(MakeLabel("State:"));
            _discordL2 = MakeDarkInput(WheelConfig.Current.DiscordCustomLine2 ?? "");
            _discordL2.TextChanged += AutoSave;
            sp.Children.Add(_discordL2);
            return sp;
        }

        // ── Hotkeys ──────────────────────────────────────────────────────────
        private StackPanel BuildHotkeysPanel()
        {
            var sp = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            sp.Children.Add(MakeSectionHeader("Keyboard Shortcuts"));
            foreach (var binding in HotkeyManager.Bindings)
            {
                var b = binding;
                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });

                row.Children.Add(new TextBlock { Text = b.Action, FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Foreground = new SolidColorBrush(Palette.TxSecond), VerticalAlignment = VerticalAlignment.Center });

                var keyDisplay = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Palette.Border2), Background = new SolidColorBrush(Palette.BgEditor), Padding = new Thickness(8, 3, 8, 3), Cursor = Cursors.Hand, ToolTip = "Click then press a key to assign", Focusable = true };
                var keyTxt = new TextBlock { Text = b.Display, FontFamily = new FontFamily("Consolas"), FontSize = 11, Foreground = new SolidColorBrush(Palette.Accent) };
                keyDisplay.Child = keyTxt;
                bool capturing = false;
                keyDisplay.MouseLeftButtonDown += (s, e) => { capturing = true; keyTxt.Text = "Press key\u2026"; keyTxt.Foreground = new SolidColorBrush(Palette.AccentHov); keyDisplay.BorderBrush = new SolidColorBrush(Palette.Accent); keyDisplay.Focus(); };
                keyDisplay.KeyDown += (s, e) =>
                {
                    if (!capturing) return; capturing = false;
                    b.Key = e.Key; b.Ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0; b.Alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0; b.Shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0; b.Enabled = b.Key != Key.None;
                    keyTxt.Text = b.Display; keyTxt.Foreground = new SolidColorBrush(Palette.Accent); keyDisplay.BorderBrush = new SolidColorBrush(Palette.Border2);
                    HotkeyManager.Save(); HotkeyManager.RefreshAll();
                    e.Handled = true;
                };
                Grid.SetColumn(keyDisplay, 1); row.Children.Add(keyDisplay);

                var clearBtn = new Button { Content = new TextBlock { Text = "\uE8BB", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10 }, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Padding = new Thickness(4), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Clear hotkey" };
                clearBtn.Click += (s, e) => { b.Key = Key.None; b.Ctrl = false; b.Alt = false; b.Shift = false; b.Enabled = false; keyTxt.Text = b.Display; HotkeyManager.Save(); HotkeyManager.RefreshAll(); };
                Grid.SetColumn(clearBtn, 2); row.Children.Add(clearBtn);
                sp.Children.Add(row);
            }
            return sp;
        }

        private void ApplyCurrentState()
        {
            var cfg = WheelConfig.Current;
            cfg.AlwaysOnTop        = _chkAlwaysOnTop?.IsChecked  == true;
            cfg.AutoInject         = _chkAutoInject?.IsChecked    == true;
            cfg.AutoSave           = _chkAutoSave?.IsChecked      == true;
            cfg.ConsoleRedir       = _chkConsoleRedir?.IsChecked  == true;
            cfg.DiscordRpc         = _chkDiscordRpc?.IsChecked    == true;
            cfg.DiscordCustom      = _chkDiscordCustom?.IsChecked == true;
            cfg.ConsoleFilter      = _consoleFilter?.Text?.Trim() ?? "MESSAGE_OUTPUT";
            cfg.DiscordCustomLine1 = _discordL1?.Text ?? "";
            cfg.DiscordCustomLine2 = _discordL2?.Text ?? "";
            cfg.AutoSaveFolder     = _autoSaveFolder?.SelectedItem?.ToString() ?? "Scripts";
            cfg.AutoSaveCustomPath = _autoSaveCustomPath?.Text?.Trim() ?? "";
            cfg.AutoSaveFileName   = string.IsNullOrWhiteSpace(_autoSaveFileName?.Text) ? "autosave.lua" : _autoSaveFileName.Text.Trim();
            cfg.EditorBgEnabled    = _chkBgEnabled?.IsChecked == true;
            cfg.EditorBgSource     = _bgSource?.Text?.Trim() ?? "";
            cfg.EditorBgBlur       = _chkBgBlur?.IsChecked == true;

            WheelConfig.Save();

            if (WindowManager.Editor != null)
            {
                if (cfg.EditorBgEnabled && !string.IsNullOrWhiteSpace(cfg.EditorBgSource))
                    WindowManager.Editor.ApplyBackground(cfg.EditorBgSource, cfg.EditorBgBlur);
                else if (!cfg.EditorBgEnabled && string.IsNullOrWhiteSpace(cfg.EditorBgSource))
                    WindowManager.Editor.ClearBackground();
            }

            if (cfg.DiscordRpc && !DiscordManager.IsEnabled)       DiscordManager.Enable();
            else if (!cfg.DiscordRpc && DiscordManager.IsEnabled)  DiscordManager.Disable();
            else                                                     DiscordManager.Update();
        }

        public void RefreshTheme() { }
    }
}
