#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using IoPath = System.IO.Path;
using Button  = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;

namespace WheelExec
{
    public class EditorWindow : BaseFloatWindow
    {
        // ── Directories ──────────────────────────────────────────────────────
        private static readonly string Root                = @"C:\Cosmic";
        private static readonly string ScriptsDir          = IoPath.Combine(Root, "Scripts");
        private static readonly string WorkspaceDir        = IoPath.Combine(Root, "Workspace");
        private static readonly string AutoExecDir         = IoPath.Combine(Root, "AutoExec");
        private static readonly string AutoExecDisabledDir = IoPath.Combine(Root, "AutoExecDisabled");
        private static readonly string TabsFile            = IoPath.Combine(Root, "Wheel_Tabs.json");

        // ── Tab ──────────────────────────────────────────────────────────────
        private class Tab
        {
            public string Id = "", Name = "", Code = "", FilePath = "";
            public bool   Modified;
            public Border Header;
        }

        private readonly List<Tab> _tabs   = new();
        private int                _actIdx = -1;
        private int                _tabIdN;
        private bool               _monacoReady;

        // ── UI refs ──────────────────────────────────────────────────────────
        private StackPanel   _tabStrip;
        private WebView2     _monaco;
        private TextBlock    _cursorTxt;
        private StackPanel   _scriptsPanel, _workspacePanel, _autoExecPanel;

        // Background layer
        private Border       _bgLayer;
        private BlurEffect   _bgBlur;

        private readonly DispatcherTimer _autoSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
        private Tab Active => (_actIdx >= 0 && _actIdx < _tabs.Count) ? _tabs[_actIdx] : null;

        public EditorWindow()
        {
            Title  = "Editor — Wheel Exec";
            Width  = 940;
            Height = 600;
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + 100;
            Top  = wa.Top + (wa.Height - Height) / 2;

            BuildEditorLayout();
            _autoSaveTimer.Tick += AutoSave_Tick;
        }

        // ── Main layout ───────────────────────────────────────────────────────
        private void BuildEditorLayout()
        {
            var edRoot = new Grid();
            edRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            edRoot.RowDefinitions.Add(new RowDefinition());
            edRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });

            // Tab bar
            var tabBar = new Border
            {
                Background      = new SolidColorBrush(Palette.BgEditor),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                BorderThickness = new Thickness(0, 0, 0, 1),
            };
            var tg = new Grid();
            tg.ColumnDefinitions.Add(new ColumnDefinition());
            tg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tabScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility   = ScrollBarVisibility.Disabled,
            };
            tabScroll.PreviewMouseWheel += (s, e) =>
            {
                tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset - e.Delta / 3.0);
                e.Handled = true;
            };
            _tabStrip = new StackPanel { Orientation = Orientation.Horizontal };
            tabScroll.Content = _tabStrip;
            tg.Children.Add(tabScroll);

            var addBtn = new Button
            {
                Content         = "+",
                Width           = 28,
                FontSize        = 16,
                Background      = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground      = new SolidColorBrush(Palette.TxMuted),
                Cursor          = Cursors.Hand,
                Margin          = new Thickness(2, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            addBtn.MouseEnter += (s, e) => addBtn.Foreground = new SolidColorBrush(Palette.Accent);
            addBtn.MouseLeave += (s, e) => addBtn.Foreground = new SolidColorBrush(Palette.TxMuted);
            addBtn.Click      += (s, e) => AddNewTab();
            Grid.SetColumn(addBtn, 1);
            tg.Children.Add(addBtn);
            tabBar.Child = tg;
            Grid.SetRow(tabBar, 0);
            edRoot.Children.Add(tabBar);

            // Content: background layer + monaco + file panel
            var contentGrid = new Grid();
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition());
            contentGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });

            // Monaco + background stack
            var monacoContainer = new Grid();

            // Background layer (behind monaco) — no effect on container,
            // blur is applied to the inner content element in ApplyBackground
            _bgLayer = new Border
            {
                Background          = Brushes.Transparent,
                Visibility          = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment   = VerticalAlignment.Stretch,
            };
            _bgLayer.Child = new Grid();
            monacoContainer.Children.Add(_bgLayer);

            // Monaco WebView on top
            _monaco = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.Transparent };
            monacoContainer.Children.Add(_monaco);

            contentGrid.Children.Add(monacoContainer);

            // File manager panel
            var filePanel = BuildFilePanel();
            Grid.SetColumn(filePanel, 1);
            contentGrid.Children.Add(filePanel);

            Grid.SetRow(contentGrid, 1);
            edRoot.Children.Add(contentGrid);

            // Toolbar
            var toolbar = BuildToolbar();
            Grid.SetRow(toolbar, 2);
            edRoot.Children.Add(toolbar);

            // Replace base content area row
            RootGrid.RowDefinitions[1] = new RowDefinition();
            RootGrid.Children.Remove(RootGrid.Children[1]);
            Grid.SetRow(edRoot, 1);
            RootGrid.Children.Add(edRoot);

            Loaded += async (s, e) =>
            {
                EnsureDirs();
                LoadTabsFromDisk();
                if (_tabs.Count == 0) AddTab("Tab 1", "");
                await InitMonaco();
                RefreshAllFileLists();
                ApplyStoredBackground();
            };
        }

        // ── Custom Background ─────────────────────────────────────────────────
        private void ApplyStoredBackground()
        {
            var cfg = WheelConfig.Current;
            if (!cfg.EditorBgEnabled || string.IsNullOrWhiteSpace(cfg.EditorBgSource)) return;
            ApplyBackground(cfg.EditorBgSource, cfg.EditorBgBlur);
        }

        public void ApplyBackground(string source, bool blur)
        {
            var cfg = WheelConfig.Current;
            cfg.EditorBgEnabled = true;
            cfg.EditorBgSource  = source;
            cfg.EditorBgBlur    = blur;
            WheelConfig.SaveAsync();

            var ext = IoPath.GetExtension(source).ToLowerInvariant().Split('?')[0]; // strip query string
            bool isVideoExt = ext is ".mp4" or ".webm" or ".avi" or ".mov" or ".mkv";
            bool isGif      = ext == ".gif";

            var innerGrid = new Grid { Background = new SolidColorBrush(Palette.BgMain) };

            // GIF and video → MediaElement with loop
            if (isVideoExt || isGif)
            {
                try
                {
                    Uri uri = source.StartsWith("http") ? new Uri(source) : new Uri(source, UriKind.Absolute);
                    var med = new MediaElement
                    {
                        Source           = uri,
                        LoadedBehavior   = MediaState.Play,
                        UnloadedBehavior = MediaState.Stop,
                        Stretch          = Stretch.UniformToFill,
                        IsMuted          = true,
                        Volume           = 0,
                    };
                    med.MediaEnded += (s, e) => { try { med.Position = TimeSpan.Zero; med.Play(); } catch { } };
                    innerGrid.Children.Add(med);
                }
                catch { }
            }
            else
            {
                // Static image (local or URL)
                try
                {
                    var img = new Image { Stretch = Stretch.UniformToFill };
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    if (source.StartsWith("http://") || source.StartsWith("https://"))
                        bmp.UriSource = new Uri(source, UriKind.Absolute);
                    else
                        bmp.UriSource = new Uri(source, UriKind.Absolute);
                    bmp.CacheOption   = BitmapCacheOption.OnLoad;
                    bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    bmp.EndInit();
                    bmp.Freeze();
                    img.Source = bmp;
                    innerGrid.Children.Add(img);
                }
                catch
                {
                    // Fallback: try as MediaElement (handles more formats)
                    try
                    {
                        var med = new MediaElement { Source = new Uri(source, UriKind.Absolute), LoadedBehavior = MediaState.Play, UnloadedBehavior = MediaState.Stop, Stretch = Stretch.UniformToFill, IsMuted = true };
                        med.MediaEnded += (s, e) => { try { med.Position = TimeSpan.Zero; med.Play(); } catch { } };
                        innerGrid.Children.Add(med);
                    }
                    catch { }
                }
            }

            // Apply blur to inner grid (not to the layer border — WV2 doesn't compose with effects)
            innerGrid.Effect    = blur ? new System.Windows.Media.Effects.BlurEffect { Radius = 14 } : null;
            _bgLayer.Child      = innerGrid;
            _bgLayer.Visibility = Visibility.Visible;

            // Make Monaco editor background transparent so the image shows through
            Exec("try{monaco.editor.defineTheme('wheelexec-bg-override',{base:'vs-dark',inherit:true,rules:[],colors:{'editor.background':'#00000001','editorGutter.background':'#00000001','editorLineNumber.background':'#00000001'}});monaco.editor.setTheme('wheelexec-bg-override');}catch(e){}");
        }

        public void ClearBackground()
        {
            var cfg = WheelConfig.Current;
            cfg.EditorBgEnabled = false;
            cfg.EditorBgSource  = "";
            WheelConfig.SaveAsync();
            _bgLayer.Visibility = Visibility.Collapsed;
            _bgLayer.Child      = new Grid();
            // Restore normal Monaco theme
            ApplyMonacoTheme();
        }

        public void SetBackgroundBlur(bool blur)
        {
            var cfg = WheelConfig.Current;
            cfg.EditorBgBlur = blur;
            WheelConfig.SaveAsync();
            if (_bgLayer.Child is FrameworkElement inner)
                inner.Effect = blur ? new System.Windows.Media.Effects.BlurEffect { Radius = 14 } : null;
        }

        // ── File manager ──────────────────────────────────────────────────────
        private TextBox _fileSearchBox;

        private Border BuildFilePanel()
        {
            var panel = new Border
            {
                Background      = new SolidColorBrush(Palette.BgMain),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                BorderThickness = new Thickness(1, 0, 0, 0),
            };

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility   = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            scroll.SetResourceReference(StyleProperty, "SlimScrollViewer");

            var sp = new StackPanel();

            // ── Header row with FILES label + Add File + Add Folder + Refresh ──
            var actionRow = new Border
            {
                Background      = new SolidColorBrush(Palette.BgPanel),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding         = new Thickness(8, 6, 8, 6),
            };
            var actionGrid = new Grid();
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition());
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var fileLabel = new TextBlock
            {
                Text              = "FILES",
                FontFamily        = new FontFamily("Segoe UI"),
                FontSize          = 9,
                FontWeight        = FontWeights.Bold,
                Foreground        = new SolidColorBrush(Palette.TxMuted),
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(2, 0, 0, 0),
            };

            // Add File button
            var addFileBtn = new Button
            {
                Content         = new TextBlock { Text = "\uE8A5", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Foreground = new SolidColorBrush(Palette.TxMuted) },
                Background      = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor          = Cursors.Hand,
                Width           = 24, Height = 24,
                ToolTip         = "New File",
            };
            addFileBtn.MouseEnter += (s, e) => (addFileBtn.Content as TextBlock).Foreground = new SolidColorBrush(Palette.Accent);
            addFileBtn.MouseLeave += (s, e) => (addFileBtn.Content as TextBlock).Foreground = new SolidColorBrush(Palette.TxMuted);
            addFileBtn.Click += (s, e) => CreateNewFile();

            // Add Folder button
            var addFolderBtn = new Button
            {
                Content         = new TextBlock { Text = "\uE8F4", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 11, Foreground = new SolidColorBrush(Palette.TxMuted) },
                Background      = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor          = Cursors.Hand,
                Width           = 24, Height = 24,
                ToolTip         = "New Folder",
            };
            addFolderBtn.MouseEnter += (s, e) => (addFolderBtn.Content as TextBlock).Foreground = new SolidColorBrush(Palette.Accent);
            addFolderBtn.MouseLeave += (s, e) => (addFolderBtn.Content as TextBlock).Foreground = new SolidColorBrush(Palette.TxMuted);
            addFolderBtn.Click += (s, e) => CreateNewFolder();

            // Refresh button
            var refreshBtn = new Button
            {
                Content         = new TextBlock { Text = "\uE72C", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10, Foreground = new SolidColorBrush(Palette.TxMuted) },
                Background      = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor          = Cursors.Hand,
                Width           = 22, Height = 22,
                ToolTip         = "Refresh",
            };
            refreshBtn.MouseEnter += (s, e) => (refreshBtn.Content as TextBlock).Foreground = new SolidColorBrush(Palette.TxSecond);
            refreshBtn.MouseLeave += (s, e) => (refreshBtn.Content as TextBlock).Foreground = new SolidColorBrush(Palette.TxMuted);
            refreshBtn.Click += (s, e) => RefreshAllFileLists();

            Grid.SetColumn(addFileBtn,   1);
            Grid.SetColumn(addFolderBtn, 2);
            Grid.SetColumn(refreshBtn,   3);
            actionGrid.Children.Add(fileLabel);
            actionGrid.Children.Add(addFileBtn);
            actionGrid.Children.Add(addFolderBtn);
            actionGrid.Children.Add(refreshBtn);
            actionRow.Child = actionGrid;
            sp.Children.Add(actionRow);

            // ── Search bar ──
            var searchBorder = new Border
            {
                Background      = new SolidColorBrush(Palette.BgEditor),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding         = new Thickness(8, 5, 8, 5),
            };
            var searchWrap = new Border
            {
                Background      = new SolidColorBrush(Palette.BgPanel),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                BorderThickness = new Thickness(1),
                CornerRadius    = new CornerRadius(6),
                Height          = 24,
            };
            var searchGrid = new Grid();
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition());
            var searchIco = new TextBlock
            {
                Text              = "\uE721",
                FontFamily        = new FontFamily("Segoe MDL2 Assets"),
                FontSize          = 9,
                Foreground        = new SolidColorBrush(Palette.TxMuted),
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(6, 0, 4, 0),
            };
            _fileSearchBox = new TextBox
            {
                Background        = Brushes.Transparent,
                BorderThickness   = new Thickness(0),
                Foreground        = new SolidColorBrush(Palette.TxSecond),
                CaretBrush        = new SolidColorBrush(Palette.Accent),
                FontFamily        = new FontFamily("Segoe UI"),
                FontSize          = 10,
                Padding           = new Thickness(2, 3, 4, 3),
                VerticalAlignment = VerticalAlignment.Center,
            };
            _fileSearchBox.TextChanged += (s, e) => RefreshAllFileLists();
            Grid.SetColumn(_fileSearchBox, 1);
            searchGrid.Children.Add(searchIco);
            searchGrid.Children.Add(_fileSearchBox);
            searchWrap.Child = searchGrid;
            searchBorder.Child = searchWrap;
            sp.Children.Add(searchBorder);

            // Folder sections
            _scriptsPanel   = new StackPanel { Visibility = Visibility.Visible };
            _workspacePanel = new StackPanel { Visibility = Visibility.Collapsed };
            _autoExecPanel  = new StackPanel { Visibility = Visibility.Collapsed };

            sp.Children.Add(BuildFolderSection("\uE8B7", "Scripts",   _scriptsPanel,   ScriptsDir));
            sp.Children.Add(BuildFolderSection("\uE74C", "Workspace", _workspacePanel, WorkspaceDir));
            sp.Children.Add(BuildFolderSection("\uE945", "AutoExec",  _autoExecPanel,  AutoExecDir, isAutoExec: true));

            scroll.Content = sp;
            panel.Child    = scroll;
            return panel;
        }

        private void CreateNewFile()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter       = "Lua|*.lua|LuaU|*.luau|Text|*.txt",
                Title        = "Create New File",
                FileName     = "new_script.lua",
                InitialDirectory = ScriptsDir,
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                File.WriteAllText(dlg.FileName, "-- New script\n");
                RefreshAllFileLists();
                AddTab(IoPath.GetFileName(dlg.FileName), "-- New script\n");
            }
            catch { }
        }

        private void CreateNewFolder()
        {
            var dlg = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent, Width = 300, Height = 130,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this, Topmost = true,
            };
            var wrap = new Border { Background = new SolidColorBrush(Palette.BgPanel), CornerRadius = new CornerRadius(12), BorderBrush = new SolidColorBrush(Palette.Border2), BorderThickness = new Thickness(1), Padding = new Thickness(16) };
            var sp2 = new StackPanel();
            sp2.Children.Add(new TextBlock { Text = "New Folder Name", FontFamily = new FontFamily("Segoe UI"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Palette.TxSecond), Margin = new Thickness(0,0,0,8) });
            var input = new TextBox { Text = "NewFolder", FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Background = new SolidColorBrush(Palette.BgEditor), Foreground = new SolidColorBrush(Palette.TxSecond), BorderBrush = new SolidColorBrush(Palette.Border2), BorderThickness = new Thickness(1), Padding = new Thickness(6,4,6,4), Margin = new Thickness(0,0,0,10) };
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var ok = MakeAccentBtn("Create", (s2, e2) =>
            {
                if (!string.IsNullOrWhiteSpace(input.Text))
                {
                    try { Directory.CreateDirectory(IoPath.Combine(ScriptsDir, input.Text.Trim())); RefreshAllFileLists(); } catch { }
                }
                dlg.Close();
            });
            var cancel = MakeGhostBtn("Cancel", (s2, e2) => dlg.Close());
            ok.Margin = new Thickness(0,0,6,0);
            btnRow.Children.Add(ok); btnRow.Children.Add(cancel);
            sp2.Children.Add(input); sp2.Children.Add(btnRow);
            wrap.Child = sp2; dlg.Content = wrap; dlg.ShowDialog();
        }

        private Border BuildFolderSection(string iconGlyph, string title, StackPanel listPanel, string dir, bool isAutoExec = false)
        {
            var wrapper = new Border();
            var inner   = new StackPanel();

            bool isOpen = listPanel.Visibility == Visibility.Visible;

            var hdr = new Border
            {
                Background      = new SolidColorBrush(Palette.BgPanel),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding         = new Thickness(8, 7, 8, 7),
                Cursor          = Cursors.Hand,
            };
            var hg = new Grid();
            hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hg.ColumnDefinitions.Add(new ColumnDefinition());
            hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ico = new TextBlock
            {
                Text              = iconGlyph,
                FontFamily        = new FontFamily("Segoe MDL2 Assets"),
                FontSize          = 11,
                Foreground        = new SolidColorBrush(Palette.TxMuted),
                Margin            = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var lbl = new TextBlock
            {
                Text              = title,
                FontFamily        = new FontFamily("Segoe UI"),
                FontSize          = 11,
                FontWeight        = FontWeights.SemiBold,
                Foreground        = new SolidColorBrush(Palette.TxSecond),
                VerticalAlignment = VerticalAlignment.Center,
            };

            // Animated arrow
            var arr = new TextBlock
            {
                Text              = isOpen ? "▾" : "▸",
                FontSize          = 9,
                Foreground        = new SolidColorBrush(Palette.Border2),
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(0, 0, 4, 0),
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
                RenderTransform   = new System.Windows.Media.RotateTransform(0),
            };

            // Count badge
            var countBadge = new Border
            {
                CornerRadius      = new CornerRadius(8),
                Background        = new SolidColorBrush(Palette.C("#1A1535")),
                Padding           = new Thickness(5, 1, 5, 1),
                Margin            = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var countTxt = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize   = 9,
                Foreground = new SolidColorBrush(Palette.C("#3D2B70")),
            };
            countBadge.Child = countTxt;

            Grid.SetColumn(lbl,        1);
            Grid.SetColumn(countBadge, 2);
            Grid.SetColumn(arr,        3);
            hg.Children.Add(ico);
            hg.Children.Add(lbl);
            hg.Children.Add(countBadge);
            hg.Children.Add(arr);
            hdr.Child = hg;

            hdr.MouseEnter += (s, e) => hdr.Background = new SolidColorBrush(Palette.C("#110E28"));
            hdr.MouseLeave += (s, e) => hdr.Background = new SolidColorBrush(Palette.BgPanel);
            hdr.MouseLeftButtonDown += (s, e) =>
            {
                bool nowOpen = listPanel.Visibility != Visibility.Visible;
                if (nowOpen)
                {
                    listPanel.Visibility = Visibility.Visible;
                    arr.Text = "▾";
                    var da = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200))
                        { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                    listPanel.BeginAnimation(OpacityProperty, da);
                }
                else
                {
                    arr.Text = "▸";
                    var da = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(140));
                    da.Completed += (_, _) => listPanel.Visibility = Visibility.Collapsed;
                    listPanel.BeginAnimation(OpacityProperty, da);
                }
            };

            inner.Children.Add(hdr);
            inner.Children.Add(listPanel);
            wrapper.Child = inner;

            // Store refresh + count action as Tag on the header border
            hdr.Tag = new Action<string>((filter) =>
            {
                RefreshFolderList(listPanel, dir, isAutoExec, filter);
                int cnt = listPanel.Children.Count;
                countTxt.Text = cnt > 0 ? cnt.ToString() : "";
            });

            return wrapper;
        }

        private void RefreshAllFileLists()
        {
            string filter = _fileSearchBox?.Text?.Trim() ?? "";
            // Invoke each section's Tag action, which both refreshes the file list
            // and updates the count badge (TextBlock captured in the closure).
            InvokeSection(_scriptsPanel,   filter);
            InvokeSection(_workspacePanel, filter);
            InvokeSection(_autoExecPanel,  filter);
        }

        /// <summary>
        /// Walks up from <paramref name="listPanel"/> to its header Border, then calls
        /// the <see cref="Action{String}"/> stored in Tag — which re-populates the list
        /// and refreshes the count badge in one shot.
        /// </summary>
        private static void InvokeSection(StackPanel listPanel, string filter)
        {
            // Tree: listPanel → inner StackPanel → wrapper Border
            //       inner.Children[0] = hdr Border  (where Tag holds the action)
            if (listPanel.Parent is StackPanel inner
                && inner.Children.Count > 0
                && inner.Children[0] is Border hdrBorder
                && hdrBorder.Tag is Action<string> action)
            {
                action(filter);
            }
        }

        private void RefreshFolderList(StackPanel target, string dir, bool isAutoExec = false, string filter = "")
        {
            target.Children.Clear();

            // For AutoExec: collect files from both AutoExec (enabled) and AutoExecDisabled (disabled)
            IEnumerable<(string file, bool enabled)> entries;
            if (isAutoExec)
            {
                var enabled  = Directory.Exists(AutoExecDir)
                    ? Directory.GetFiles(AutoExecDir)
                        .Where(f => new[] { ".lua", ".luau", ".txt" }.Contains(IoPath.GetExtension(f).ToLower()))
                        .Select(f => (f, true))
                    : Enumerable.Empty<(string, bool)>();

                var disabled = Directory.Exists(AutoExecDisabledDir)
                    ? Directory.GetFiles(AutoExecDisabledDir)
                        .Where(f => new[] { ".lua", ".luau", ".txt" }.Contains(IoPath.GetExtension(f).ToLower()))
                        .Select(f => (f, false))
                    : Enumerable.Empty<(string, bool)>();

                entries = enabled.Concat(disabled)
                    .Where(e => string.IsNullOrEmpty(filter) || IoPath.GetFileName(e.Item1).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(e => IoPath.GetFileName(e.Item1));
            }
            else
            {
                if (!Directory.Exists(dir)) return;
                entries = Directory.GetFiles(dir)
                    .Where(f => new[] { ".lua", ".luau", ".txt" }.Contains(IoPath.GetExtension(f).ToLower()))
                    .Where(f => string.IsNullOrEmpty(filter) || IoPath.GetFileName(f).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(f => IoPath.GetFileName(f))
                    .Select(f => (f, true));
            }

            foreach (var (file, fileEnabled) in entries)
            {
                var fname = IoPath.GetFileName(file);
                var ext   = IoPath.GetExtension(file).ToLower();

                var row = new Border
                {
                    Background      = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor          = Cursors.Hand,
                    Padding         = new Thickness(0, 1, 0, 1),
                };
                row.MouseEnter += (s, e) =>
                {
                    row.Background = new SolidColorBrush(Palette.C("#0F0D28"));
                    var da = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120));
                    row.BeginAnimation(OpacityProperty, da);
                };
                row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;

                var g = new Grid { Margin = new Thickness(6, 4, 8, 4) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                if (isAutoExec) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                string fileIconGlyph = ext == ".txt" ? "\uE8A5" : "\uE943";
                var fileIco = new TextBlock
                {
                    Text              = fileIconGlyph,
                    FontFamily        = new FontFamily("Segoe MDL2 Assets"),
                    FontSize          = 11,
                    Foreground        = new SolidColorBrush(ext == ".txt" ? Palette.C("#2A2050") : Palette.C("#4A3880")),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin            = new Thickness(2, 0, 6, 0),
                };

                var nameTxt = new TextBlock
                {
                    Text              = fname,
                    FontFamily        = new FontFamily("Consolas"),
                    FontSize          = 10,
                    Foreground        = new SolidColorBrush(fileEnabled ? Palette.C("#5A5090") : Palette.TxMuted),
                    TextTrimming      = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Opacity           = fileEnabled ? 1.0 : 0.5,
                };
                Grid.SetColumn(nameTxt, 1);

                g.Children.Add(fileIco);
                g.Children.Add(nameTxt);

                if (isAutoExec)
                {
                    var tog = MakeToggle("", fileEnabled, (s, e) =>
                    {
                        var chk      = (System.Windows.Controls.CheckBox)s;
                        bool nowOn   = chk.IsChecked == true;
                        string src   = nowOn
                            ? IoPath.Combine(AutoExecDisabledDir, fname)
                            : IoPath.Combine(AutoExecDir, fname);
                        string dst   = nowOn
                            ? IoPath.Combine(AutoExecDir, fname)
                            : IoPath.Combine(AutoExecDisabledDir, fname);
                        try
                        {
                            Directory.CreateDirectory(IoPath.GetDirectoryName(dst));
                            if (File.Exists(src)) File.Move(src, dst, overwrite: true);
                        }
                        catch { }
                        RefreshAllFileLists();
                    });
                    tog.Margin            = new Thickness(0);
                    tog.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(tog, 2);
                    g.Children.Add(tog);
                }

                row.Child = g;
                var localFile = file;
                row.MouseLeftButtonDown += (s, e) =>
                {
                    try { AddTab(fname, File.ReadAllText(localFile)); }
                    catch { }
                };
                row.MouseRightButtonDown += (s, e) =>
                {
                    e.Handled = true;
                    ShowFileContextMenu(localFile, IoPath.GetDirectoryName(localFile), isAutoExec, row);
                };
                target.Children.Add(row);
            }
        }

        // ── Toolbar ───────────────────────────────────────────────────────────
        // ── Animated toolbar icon button ─────────────────────────────────────
        private static Button MakeToolBtn(string glyph, string label, string tooltip, RoutedEventHandler click)
        {
            var ico = new TextBlock
            {
                Text              = glyph,
                FontFamily        = new FontFamily("Segoe MDL2 Assets"),
                FontSize          = 13,
                Foreground        = new SolidColorBrush(Palette.TxMuted),
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(0, 0, label.Length > 0 ? 5 : 0, 0),
                RenderTransformOrigin = new System.Windows.Point(0.5, 0.5),
                RenderTransform   = new ScaleTransform(1, 1),
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(ico);
            if (label.Length > 0)
                sp.Children.Add(new TextBlock
                {
                    Text              = label,
                    FontFamily        = new FontFamily("Segoe UI"),
                    FontSize          = 11,
                    Foreground        = new SolidColorBrush(Palette.TxMuted),
                    VerticalAlignment = VerticalAlignment.Center,
                });

            var btn = new Button
            {
                Content         = sp,
                Background      = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor          = Cursors.Hand,
                Padding         = new Thickness(8, 0, 8, 0),
                ToolTip         = tooltip,
            };

            btn.MouseEnter += (s, e) =>
            {
                ico.Foreground = new SolidColorBrush(Palette.Accent);
                if (sp.Children.Count > 1 && sp.Children[1] is TextBlock lbl)
                    lbl.Foreground = new SolidColorBrush(Palette.TxSecond);
                var a = new DoubleAnimation(1.0, 1.20, TimeSpan.FromMilliseconds(130))
                    { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 } };
                (ico.RenderTransform as ScaleTransform)?.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                (ico.RenderTransform as ScaleTransform)?.BeginAnimation(ScaleTransform.ScaleYProperty, a.Clone());
            };
            btn.MouseLeave += (s, e) =>
            {
                ico.Foreground = new SolidColorBrush(Palette.TxMuted);
                if (sp.Children.Count > 1 && sp.Children[1] is TextBlock lbl)
                    lbl.Foreground = new SolidColorBrush(Palette.TxMuted);
                var a = new DoubleAnimation(1.20, 1.0, TimeSpan.FromMilliseconds(120))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                (ico.RenderTransform as ScaleTransform)?.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                (ico.RenderTransform as ScaleTransform)?.BeginAnimation(ScaleTransform.ScaleYProperty, a.Clone());
            };
            btn.Click += click;
            return btn;
        }

        private Border BuildToolbar()
        {
            var bdr = new Border
            {
                Background      = new SolidColorBrush(Palette.BgEditor),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding         = new Thickness(6, 0, 6, 0),
                Height          = 38,
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // ── Left group: file ops + save group + cursor ──
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // Open
            left.Children.Add(MakeToolBtn("\uE8E5", "Open", "Open file (Ctrl+O)", (s, e) => OpenFile()));
            left.Children.Add(MakeSep());

            // Save to File
            left.Children.Add(MakeToolBtn("\uE74E", "Save", "Save to file (Ctrl+S)", (s, e) => SaveCurrent()));
            left.Children.Add(MakeSep());

            // Save to Scripts
            left.Children.Add(MakeToolBtn("\uE8B7", "Scripts", "Save to Scripts folder", (s, e) => SaveToFolder(ScriptsDir)));
            left.Children.Add(MakeSep());

            // Save to Workspace
            left.Children.Add(MakeToolBtn("\uE74C", "Workspace", "Save to Workspace folder", (s, e) => SaveToFolder(WorkspaceDir)));
            left.Children.Add(MakeSep());

            // Save to AutoExec
            left.Children.Add(MakeToolBtn("\uE945", "AutoExec", "Save to AutoExec folder", (s, e) => SaveToFolder(AutoExecDir)));
            left.Children.Add(MakeSep());

            // Clear
            left.Children.Add(MakeToolBtn("\uE74D", "", "Clear editor", (s, e) => ClearEditor()));

            left.Children.Add(new Border { Width = 16 });

            _cursorTxt = new TextBlock
            {
                Text              = "Ln 1, Col 1",
                FontFamily        = new FontFamily("Consolas"),
                FontSize          = 9,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground        = new SolidColorBrush(Palette.TxMuted),
            };
            left.Children.Add(_cursorTxt);

            // ── Right group: inject + client selector + execute ──
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // Inject
            right.Children.Add(MakeToolBtn("\uE72E", "Inject", "Inject into Roblox", (s, e) => _ = WindowManager.Home.DoInjectAsync()));
            right.Children.Add(new Border { Width = 8 });

            // Client selector
            var clientDropBtn = new Button
            {
                Content = BuildClientLabel(),
                Background      = new SolidColorBrush(Palette.BgPanel),
                BorderBrush     = new SolidColorBrush(Palette.Border1),
                BorderThickness = new Thickness(1, 1, 0, 1),
                Cursor          = Cursors.Hand,
                Padding         = new Thickness(8, 4, 8, 4),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip         = "Select target client",
            };
            clientDropBtn.MouseEnter += (s, e) => clientDropBtn.BorderBrush = new SolidColorBrush(Palette.Border2);
            clientDropBtn.MouseLeave += (s, e) => clientDropBtn.BorderBrush = new SolidColorBrush(Palette.Border1);
            clientDropBtn.Click += (s, e) => ShowClientDropdown(clientDropBtn);
            _clientDropBtn = clientDropBtn;

            var execBtn = MakeAccentBtn("Execute ▶", (s, e) => ExecuteScript());
            right.Children.Add(clientDropBtn);
            right.Children.Add(execBtn);

            Grid.SetColumn(right, 1);
            g.Children.Add(left); g.Children.Add(right);
            bdr.Child = g;
            return bdr;
        }

        private Button _clientDropBtn;

        private StackPanel BuildClientLabel()
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock
            {
                Text              = "",
                FontFamily        = new FontFamily("Segoe MDL2 Assets"),
                FontSize          = 11,
                Foreground        = new SolidColorBrush(Palette.TxMuted),
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(0, 0, 5, 0),
            });
            sp.Children.Add(new TextBlock
            {
                Text              = "All Clients",
                FontFamily        = new FontFamily("Segoe UI"),
                FontSize          = 11,
                Foreground        = new SolidColorBrush(Palette.TxMuted),
                VerticalAlignment = VerticalAlignment.Center,
                Tag               = "clientLabel",
            });
            sp.Children.Add(new TextBlock
            {
                Text              = "",
                FontFamily        = new FontFamily("Segoe MDL2 Assets"),
                FontSize          = 8,
                Foreground        = new SolidColorBrush(Palette.TxMuted),
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(5, 0, 0, 0),
            });
            return sp;
        }

        private void UpdateClientDropLabel()
        {
            if (_clientDropBtn?.Content is not StackPanel sp) return;
            foreach (var child in sp.Children)
                if (child is TextBlock tb && tb.Tag as string == "clientLabel")
                {
                    tb.Text = _selectedClientPid > 0
                        ? WindowManager.GetClientName(_selectedClientPid)
                        : "All Clients";
                    break;
                }
        }

        private static Border MakeSep() => new Border
        {
            Width      = 1, Height = 18,
            Background = new SolidColorBrush(Palette.Border1),
            Margin     = new Thickness(3, 0, 3, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };

        // ── Save dropdown popup ───────────────────────────────────────────────
        private void ShowSaveDropdown(UIElement target)
        {
            var cm = new ContextMenu
            {
                Background      = new SolidColorBrush(Palette.BgPanel),
                BorderBrush     = new SolidColorBrush(Palette.Border2),
                BorderThickness = new Thickness(1),
                Placement       = System.Windows.Controls.Primitives.PlacementMode.Top,
            };

            void AddSaveItem(string icon, string label, Action action)
            {
                var mi = new MenuItem
                {
                    Background      = Brushes.Transparent,
                    Foreground      = new SolidColorBrush(Palette.TxSecond),
                    FontFamily      = new FontFamily("Segoe UI"),
                    FontSize        = 12,
                    BorderThickness = new Thickness(0),
                };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Margin = new Thickness(0,0,8,0), VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
                mi.Header = sp;
                mi.Click += (s, e) => action();
                cm.Items.Add(mi);
            }

            AddSaveItem("\uE74E", "Save to File",      () => SaveCurrent());
            AddSaveItem("\uE8B7", "Save to Scripts",   () => SaveToFolder(ScriptsDir));
            AddSaveItem("\uE74C", "Save to Workspace", () => SaveToFolder(WorkspaceDir));
            AddSaveItem("\uE945", "Save to AutoExec",  () => SaveToFolder(AutoExecDir));

            cm.PlacementTarget = target;
            cm.IsOpen = true;
        }

        private void SaveToFolder(string dir)
        {
            var tab = Active; if (tab == null) return;
            string name = tab.Name;
            if (!name.EndsWith(".lua") && !name.EndsWith(".luau") && !name.EndsWith(".txt"))
                name += ".lua";
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(IoPath.Combine(dir, name), tab.Code ?? "");
                tab.Modified = false;
                StyleTab(tab, _tabs.IndexOf(tab) == _actIdx);
                RefreshAllFileLists();
            }
            catch { }
        }

        // ── Client Manager dropdown — beautiful rounded popup ────────────────
        private int _selectedClientPid = -1;
        private Popup _clientPopup;

        private void ShowClientDropdown(UIElement target)
        {
            _clientPopup?.FindName("");
            if (_clientPopup != null) { _clientPopup.IsOpen = false; _clientPopup = null; return; }

            var clients = Cosmic.GetClients();
            var items   = new StackPanel { Margin = new Thickness(2) };

            // Empty state
            if (clients.Count == 0)
            {
                items.Children.Add(new TextBlock
                {
                    Text              = "No clients connected",
                    FontFamily        = new FontFamily("Segoe UI"),
                    FontSize          = 11,
                    Foreground        = new SolidColorBrush(Palette.TxMuted),
                    Margin            = new Thickness(10, 8, 10, 8),
                    HorizontalAlignment = HorizontalAlignment.Center,
                });
            }
            else
            {
                // All Clients row
                items.Children.Add(PopupDropdown.MakeItem(
                    "", "All Clients",
                    isSelected: _selectedClientPid == -1,
                    onClick: () =>
                    {
                        _selectedClientPid = -1;
                        UpdateClientDropLabel();
                        if (_clientPopup != null) _clientPopup.IsOpen = false;
                    }
                ));

                // Divider
                items.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Palette.Border1), Margin = new Thickness(6, 2, 6, 2) });

                // Per-client rows
                foreach (var client in clients)
                {
                    var localPid  = client.Pid;
                    var name      = WindowManager.GetClientName(client.Pid);
                    items.Children.Add(PopupDropdown.MakeItem(
                        "", $"{name}  [PID {localPid}]",
                        isSelected: _selectedClientPid == localPid,
                        onClick: () =>
                        {
                            _selectedClientPid = localPid;
                            UpdateClientDropLabel();
                            if (_clientPopup != null) _clientPopup.IsOpen = false;
                        }
                    ));
                }
            }

            _clientPopup = PopupDropdown.Show(target, items, System.Windows.Controls.Primitives.PlacementMode.Top);
            _clientPopup.Closed += (s, e) => _clientPopup = null;
        }

        public void ExecuteScript()
        {
            var code = Active?.Code ?? "";
            if (string.IsNullOrWhiteSpace(code) || Cosmic.ClientCount == 0) return;
            try
            {
                if (_selectedClientPid > 0)
                    Task.Run(() => Cosmic.Execute(_selectedClientPid, code));
                else
                    Task.Run(() => Cosmic.Execute(code));
            }
            catch { }
        }

        // ── Monaco ────────────────────────────────────────────────────────────
        private async Task InitMonaco()
        {
            try
            {
                var dataDir = IoPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WheelExec", "WebView2");
                var env = await CoreWebView2Environment.CreateAsync(null, dataDir);
                await _monaco.EnsureCoreWebView2Async(env);
                _monaco.CoreWebView2.WebMessageReceived += Monaco_Msg;

                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using var stream = asm.GetManifestResourceStream("WheelExec.monaco_editor.html");
                if (stream != null)
                {
                    using var reader = new System.IO.StreamReader(stream);
                    _monaco.NavigateToString(reader.ReadToEnd());
                }
            }
            catch { }
        }

        private void Monaco_Msg(object s, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                using var doc  = JsonDocument.Parse(e.TryGetWebMessageAsString());
                var root = doc.RootElement;
                switch (root.GetProperty("type").GetString())
                {
                    case "ready":
                        _monacoReady = true;
                        foreach (var t in _tabs) MonacoSetContent(t.Id, t.Code);
                        if (Active != null) MonacoSwitch(Active.Id, Active.Code);
                        ApplyMonacoTheme();
                        // If background is active, make editor transparent
                        if (WheelConfig.Current.EditorBgEnabled && !string.IsNullOrWhiteSpace(WheelConfig.Current.EditorBgSource))
                            Exec("try{monaco.editor.defineTheme('wheelexec-bg-override',{base:'vs-dark',inherit:true,rules:[],colors:{'editor.background':'#00000001','editorGutter.background':'#00000001','editorLineNumber.background':'#00000001'}});monaco.editor.setTheme('wheelexec-bg-override');}catch(e){}");
                        break;
                    case "contentChanged":
                        var tid = root.GetProperty("tabId").GetString();
                        var val = root.GetProperty("value").GetString() ?? "";
                        var tab = _tabs.FirstOrDefault(t => t.Id == tid);
                        if (tab != null)
                        {
                            tab.Code = val;
                            if (!tab.Modified) { tab.Modified = true; StyleTab(tab, _tabs.IndexOf(tab) == _actIdx); }
                            if (WheelConfig.Current.AutoSave) { _autoSaveTimer.Stop(); _autoSaveTimer.Start(); }
                        }
                        break;
                    case "cursorChanged":
                        _cursorTxt.Text = $"Ln {root.GetProperty("line").GetInt32()}, Col {root.GetProperty("col").GetInt32()}";
                        break;
                }
            }
            catch { }
        }

        private void Exec(string js) { if (_monacoReady) try { _monaco.CoreWebView2?.ExecuteScriptAsync(js); } catch { } }
        private void MonacoSwitch(string id, string txt) => Exec($"window.monacoSwitchTab('{Esc(id)}','{Esc(txt)}');");
        private void MonacoSetContent(string id, string txt) => Exec($"window.monacoSetTabContent('{Esc(id)}','{Esc(txt)}');");
        private void MonacoCloseTab(string id) => Exec($"window.monacoCloseTab('{Esc(id)}');");
        private void ApplyMonacoTheme()
        {
            var cfg = WheelConfig.Current;
            if (cfg.Theme == "Custom" && cfg.CustomThemePalette?.Length >= 14)
                Exec($"window.monacoSetCustomTheme&&window.monacoSetCustomTheme({JsonSerializer.Serialize(cfg.CustomThemePalette)});");
            else
                Exec($"window.monacoSetTheme&&window.monacoSetTheme('{cfg.Theme}');");
        }
        private static string Esc(string s) => (s??"").Replace("\\","\\\\").Replace("'","\\'").Replace("\r\n","\\n").Replace("\n","\\n").Replace("\r","\\n").Replace("\t","\\t");

        // ── Tabs ──────────────────────────────────────────────────────────────
        private string NewId() => (++_tabIdN).ToString();
        public void AddNewTab() => AddTab($"Tab {_tabs.Count + 1}", "");

        public void AddTab(string name, string code)
        {
            var tab = new Tab { Id = NewId(), Name = name, Code = code ?? "" };
            tab.Header = BuildTabHeader(tab);
            _tabs.Add(tab);
            _tabStrip.Children.Add(tab.Header);
            SelectTab(_tabs.Count - 1);
            if (_monacoReady) MonacoSwitch(tab.Id, tab.Code);
        }

        private Border BuildTabHeader(Tab tab)
        {
            var b = new Border
            {
                CornerRadius    = new CornerRadius(7, 7, 0, 0),
                BorderThickness = new Thickness(1, 1, 1, 0),
                Margin          = new Thickness(2, 4, 2, 0),
                Height          = 24,
                Cursor          = Cursors.Hand,
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var lbl = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 4, 0), Tag = "L" };
            var xBtn = new Button
            {
                Content         = new TextBlock { Text = "\uE711", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 9 },
                Width           = 18, Height = 18,
                Margin          = new Thickness(0, 0, 4, 0),
                Background      = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor          = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
            };
            xBtn.Click += (_, _) => { int i = _tabs.IndexOf(tab); if (i >= 0) CloseTab(i); };
            Grid.SetColumn(xBtn, 1);
            g.Children.Add(lbl); g.Children.Add(xBtn);
            b.Child = g;
            b.MouseLeftButtonDown += (_, _) => { int i = _tabs.IndexOf(tab); if (i >= 0) SelectTab(i); };
            b.MouseRightButtonDown += (_, e) => { e.Handled = true; ShowTabContextMenu(tab, b); };
            StyleTab(tab, false);
            return b;
        }


        private void ShowTabContextMenu(Tab tab, UIElement target)
        {
            var cm = new ContextMenu
            {
                Background      = new SolidColorBrush(Palette.BgPanel),
                BorderBrush     = new SolidColorBrush(Palette.Border2),
                BorderThickness = new Thickness(1),
            };

            void AddItem(string icon, string text, Action action)
            {
                var mi = new MenuItem
                {
                    Background  = Brushes.Transparent,
                    Foreground  = new SolidColorBrush(Palette.TxSecond),
                    FontFamily  = new FontFamily("Segoe UI"),
                    FontSize    = 12,
                    BorderThickness = new Thickness(0),
                };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Margin = new Thickness(0,0,8,0), VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
                mi.Header = sp;
                mi.Click += (s, e) => action();
                cm.Items.Add(mi);
            }

            void AddSep() => cm.Items.Add(new Separator { Background = new SolidColorBrush(Palette.Border1), Margin = new Thickness(6,2,6,2) });

            AddItem("", "Rename tab", () =>
            {
                // Simple rename via input dialog
                var dlg = new Window
                {
                    WindowStyle = WindowStyle.None, AllowsTransparency = true,
                    Background = Brushes.Transparent, Width = 300, Height = 120,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this,
                    Topmost = true,
                };
                var wrap = new Border { Background = new SolidColorBrush(Palette.BgPanel), CornerRadius = new CornerRadius(12), BorderBrush = new SolidColorBrush(Palette.Border2), BorderThickness = new Thickness(1), Padding = new Thickness(16) };
                var sp2 = new StackPanel();
                sp2.Children.Add(new TextBlock { Text = "Rename Tab", FontFamily = new FontFamily("Segoe UI"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Palette.TxSecond), Margin = new Thickness(0,0,0,8) });
                var input = new TextBox { Text = tab.Name, FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Background = new SolidColorBrush(Palette.BgEditor), Foreground = new SolidColorBrush(Palette.TxSecond), BorderBrush = new SolidColorBrush(Palette.Border2), BorderThickness = new Thickness(1), Padding = new Thickness(6,4,6,4), Margin = new Thickness(0,0,0,10) };
                var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                var ok = MakeAccentBtn("OK",     (s2,e2) => { if (!string.IsNullOrWhiteSpace(input.Text)) { tab.Name = input.Text.Trim(); StyleTab(tab, _tabs.IndexOf(tab)==_actIdx); } dlg.Close(); });
                var cancel = MakeGhostBtn("Cancel", (s2,e2) => dlg.Close());
                ok.Margin = new Thickness(0,0,6,0);
                btnRow.Children.Add(ok); btnRow.Children.Add(cancel);
                sp2.Children.Add(input); sp2.Children.Add(btnRow);
                wrap.Child = sp2; dlg.Content = wrap;
                dlg.ShowDialog();
            });

            AddItem("", "Duplicate tab", () =>
            {
                AddTab(tab.Name + " (copy)", tab.Code ?? "");
            });

            AddSep();

            AddItem("", "Close tab", () =>
            {
                int i = _tabs.IndexOf(tab);
                if (i >= 0) CloseTab(i);
            });

            AddItem("", "Close all other tabs", () =>
            {
                var toClose = _tabs.Where(t => t != tab).ToList();
                foreach (var t in toClose)
                {
                    MonacoCloseTab(t.Id);
                    _tabStrip.Children.Remove(t.Header);
                    _tabs.Remove(t);
                }
                _actIdx = -1;
                SelectTab(0);
            });

            cm.PlacementTarget = target;
            cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            cm.IsOpen = true;
        }

        private void SelectTab(int idx)
        {
            if (idx < 0 || idx >= _tabs.Count) return;
            if (_actIdx >= 0 && _actIdx < _tabs.Count && _actIdx != idx) StyleTab(_tabs[_actIdx], false);
            _actIdx = idx;
            StyleTab(_tabs[idx], true);
            if (_monacoReady) MonacoSwitch(_tabs[idx].Id, _tabs[idx].Code);
        }

        private void CloseTab(int idx)
        {
            if (_tabs.Count <= 1) return;
            var tab = _tabs[idx];
            MonacoCloseTab(tab.Id);
            _tabStrip.Children.Remove(tab.Header);
            _tabs.RemoveAt(idx);
            _actIdx = -1;
            SelectTab(Math.Min(idx, _tabs.Count - 1));
        }

        private void StyleTab(Tab tab, bool active)
        {
            if (tab?.Header == null) return;
            var actBg  = ThemeApplicator.Lerp(Palette.BgPanel, Palette.Accent, 0.10f);
            var inaBg  = Palette.BgMain;
            var actBdr = ThemeApplicator.Lerp(Palette.Border1, Palette.Accent, 0.35f);
            var inaBdr = Palette.Border1;

            tab.Header.Background      = new SolidColorBrush(active ? actBg  : inaBg);
            tab.Header.BorderBrush     = new SolidColorBrush(active ? actBdr : inaBdr);
            tab.Header.BorderThickness = new Thickness(1, 1, 1, active ? 0 : 1);
            tab.Header.CornerRadius    = new CornerRadius(7, 7, 0, 0);

            if (tab.Header.Child is Grid g)
                foreach (UIElement el in g.Children)
                {
                    if (el is TextBlock tb && tb.Tag?.ToString() == "L")
                    {
                        tb.Foreground = new SolidColorBrush(active ? Palette.TxPrimary : Palette.TxMuted);
                        tb.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                        tb.Text       = tab.Name + (tab.Modified ? " ●" : "");
                    }
                    if (el is Button btn && btn.Content is TextBlock btb)
                        btb.Foreground = new SolidColorBrush(active ? Palette.TxMuted : ThemeApplicator.Lerp(Palette.BgPanel, Palette.Border1, 0.8f));
                }
        }

        // ── File actions ──────────────────────────────────────────────────────
        public void OpenFile()
        {
            var dlg = new OpenFileDialog { Filter = "Lua|*.lua;*.luau|Text|*.txt|All|*.*" };
            if (dlg.ShowDialog() != true) return;
            try { AddTab(IoPath.GetFileName(dlg.FileName), File.ReadAllText(dlg.FileName)); }
            catch { }
        }

        public void SaveCurrent()
        {
            var tab = Active; if (tab == null) return;
            var path = tab.FilePath;
            if (string.IsNullOrEmpty(path))
            {
                var dlg = new SaveFileDialog { Filter = "Lua|*.lua|Text|*.txt", FileName = tab.Name };
                if (dlg.ShowDialog() != true) return;
                path = dlg.FileName; tab.FilePath = path; tab.Name = IoPath.GetFileName(path);
                StyleTab(tab, true);
            }
            try { File.WriteAllText(path, tab.Code ?? ""); tab.Modified = false; StyleTab(tab, _tabs.IndexOf(tab) == _actIdx); }
            catch { }
        }

        // ExecuteScript is defined above with client selection support

        public void NextTab() { if (_tabs.Count > 0) SelectTab((_actIdx + 1) % _tabs.Count); }

        private void ClearEditor()
        {
            var tab = Active; if (tab == null) return;
            tab.Code = ""; tab.Modified = false;
            StyleTab(tab, true);
            MonacoSwitch(tab.Id, "");
        }

        // ── Persistence ───────────────────────────────────────────────────────
        private void LoadTabsFromDisk()
        {
            try
            {
                if (!File.Exists(TabsFile)) return;
                var data = JsonSerializer.Deserialize<List<TabData>>(File.ReadAllText(TabsFile));
                if (data != null) foreach (var d in data) AddTab(d.Name ?? "Tab", d.Code ?? "");
            }
            catch { }
        }

        public void SaveTabsToDisk()
        {
            try
            {
                var data = _tabs.Select(t => new TabData { Name = t.Name, Code = t.Code }).ToList();
                Directory.CreateDirectory(Root);
                File.WriteAllText(TabsFile, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }

        private class TabData { public string Name { get; set; } public string Code { get; set; } }


        private void ShowFileContextMenu(string filePath, string dir, bool isAutoExec, UIElement target)
        {
            var fname = IoPath.GetFileName(filePath);
            var cm = new ContextMenu
            {
                Background      = new SolidColorBrush(Palette.BgPanel),
                BorderBrush     = new SolidColorBrush(Palette.Border2),
                BorderThickness = new Thickness(1),
            };

            void Item(string icon, string text, Action action)
            {
                var mi = new MenuItem { Background = Brushes.Transparent, Foreground = new SolidColorBrush(Palette.TxSecond), FontFamily = new FontFamily("Segoe UI"), FontSize = 12, BorderThickness = new Thickness(0) };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 12, Margin = new Thickness(0,0,8,0), VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
                mi.Header = sp; mi.Click += (s, e) => action(); cm.Items.Add(mi);
            }
            void Sep() => cm.Items.Add(new Separator { Background = new SolidColorBrush(Palette.Border1), Margin = new Thickness(6,2,6,2) });

            Item("", "Open in editor", () =>
            {
                try { AddTab(fname, File.ReadAllText(filePath)); } catch { }
            });

            Sep();

            if (isAutoExec)
            {
                Item("", "Send to Scripts", () =>
                {
                    try
                    {
                        var dest = IoPath.Combine(ScriptsDir, fname);
                        File.Copy(filePath, dest, overwrite: true);
                        RefreshAllFileLists();
                    }
                    catch { }
                });
                Item("", "Send to Workspace", () =>
                {
                    try { File.Copy(filePath, IoPath.Combine(WorkspaceDir, fname), true); RefreshAllFileLists(); } catch { }
                });
            }
            else
            {
                Item("", "Send to AutoExec", () =>
                {
                    try { File.Copy(filePath, IoPath.Combine(AutoExecDir, fname), true); RefreshAllFileLists(); } catch { }
                });
                if (dir != WorkspaceDir)
                    Item("", "Send to Workspace", () =>
                    {
                        try { File.Copy(filePath, IoPath.Combine(WorkspaceDir, fname), true); RefreshAllFileLists(); } catch { }
                    });
                if (dir != ScriptsDir)
                    Item("", "Send to Scripts", () =>
                    {
                        try { File.Copy(filePath, IoPath.Combine(ScriptsDir, fname), true); RefreshAllFileLists(); } catch { }
                    });
            }

            Sep();

            Item("", "Rename", () =>
            {
                var dlg = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Width = 300, Height = 120, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = this, Topmost = true };
                var wrap = new Border { Background = new SolidColorBrush(Palette.BgPanel), CornerRadius = new CornerRadius(12), BorderBrush = new SolidColorBrush(Palette.Border2), BorderThickness = new Thickness(1), Padding = new Thickness(16) };
                var sp2 = new StackPanel();
                sp2.Children.Add(new TextBlock { Text = "Rename File", FontFamily = new FontFamily("Segoe UI"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Palette.TxSecond), Margin = new Thickness(0,0,0,8) });
                var input = new TextBox { Text = IoPath.GetFileNameWithoutExtension(fname), FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Background = new SolidColorBrush(Palette.BgEditor), Foreground = new SolidColorBrush(Palette.TxSecond), BorderBrush = new SolidColorBrush(Palette.Border2), BorderThickness = new Thickness(1), Padding = new Thickness(6,4,6,4), Margin = new Thickness(0,0,0,10) };
                var btnRow2 = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                var ok2 = MakeAccentBtn("OK", (s2,e2) =>
                {
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(input.Text))
                        {
                            var newName = input.Text.Trim() + IoPath.GetExtension(fname);
                            var newPath = IoPath.Combine(IoPath.GetDirectoryName(filePath)!, newName);
                            File.Move(filePath, newPath);
                            RefreshAllFileLists();
                        }
                    }
                    catch { }
                    dlg.Close();
                });
                var cancel2 = MakeGhostBtn("Cancel", (s2,e2) => dlg.Close());
                ok2.Margin = new Thickness(0,0,6,0);
                btnRow2.Children.Add(ok2); btnRow2.Children.Add(cancel2);
                sp2.Children.Add(input); sp2.Children.Add(btnRow2);
                wrap.Child = sp2; dlg.Content = wrap; dlg.ShowDialog();
            });

            Item("", "Delete", () =>
            {
                try { File.Delete(filePath); RefreshAllFileLists(); } catch { }
            });

            cm.PlacementTarget = target;
            cm.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            cm.IsOpen = true;
        }

        private void AutoSave_Tick(object s, EventArgs e)
        {
            _autoSaveTimer.Stop();
            var tab = Active;
            if (tab == null || string.IsNullOrWhiteSpace(tab.Code)) return;

            var cfg  = WheelConfig.Current;
            string folder = cfg.AutoSaveFolder ?? "Scripts";
            string fname  = string.IsNullOrWhiteSpace(cfg.AutoSaveFileName) ? "autosave.lua" : cfg.AutoSaveFileName;
            string dir = folder switch
            {
                "Workspace" => WorkspaceDir,
                "AutoExec"  => AutoExecDir,
                "Custom…"   => cfg.AutoSaveCustomPath,
                _           => ScriptsDir,
            };
            if (string.IsNullOrWhiteSpace(dir)) return;
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(IoPath.Combine(dir, fname), tab.Code ?? "");
                tab.Modified = false;
                StyleTab(tab, _tabs.IndexOf(tab) == _actIdx);
            }
            catch { }
        }

        private static void EnsureDirs()
        {
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(ScriptsDir);
            Directory.CreateDirectory(WorkspaceDir);
            Directory.CreateDirectory(AutoExecDir);
            Directory.CreateDirectory(AutoExecDisabledDir);
        }

        public void RefreshTheme()
        {
            ApplyMonacoTheme();
            // Restyle all tabs with current palette
            for (int i = 0; i < _tabs.Count; i++)
                StyleTab(_tabs[i], i == _actIdx);
        }
    }

    public static class HomeWindowExt
    {
        public static async Task DoInjectAsync(this HomeWindow h)
        {
            try
            {
                var pids = await Task.Run(() => Cosmic.GetRobloxProcesses());
                if (pids.Count == 0) return;
                await Task.Run(() => Cosmic.Attach());
            }
            catch { }
        }
    }
}
