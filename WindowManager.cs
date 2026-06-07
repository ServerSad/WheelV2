#nullable disable
using System.Collections.Concurrent;
using System.Windows;

namespace WheelExec
{
    public static class WindowManager
    {
        public static HomeWindow          Home          { get; private set; }
        public static EditorWindow        Editor        { get; private set; }
        public static HubWindow           Hub           { get; private set; }
        public static SettingsFloatWindow Settings      { get; private set; }
        public static ClientManagerWindow ClientManager { get; private set; }
        public static SidebarWindow       Sidebar       { get; set; }

        private static readonly ConcurrentDictionary<int, string> _clientNames  = new();
        private static readonly ConcurrentDictionary<int, long>   _clientUserIds = new();

        public static string GetClientName(int pid)
        {
            if (_clientNames.TryGetValue(pid, out var name) && !string.IsNullOrEmpty(name))
                return name;
            return $"PID {pid}";
        }

        public static long GetClientUserId(int pid)
        {
            _clientUserIds.TryGetValue(pid, out long id);
            return id;
        }

        private static bool _shuttingDown = false;

        public static void Init(HomeWindow h, EditorWindow e, HubWindow hub,
                                SettingsFloatWindow s, ClientManagerWindow cm)
        {
            Home = h; Editor = e; Hub = hub; Settings = s; ClientManager = cm;

            Cosmic.OnClientConnected += pid =>
            {
                h.Dispatcher.Invoke(() =>
                {
                    h.OnConnected(pid);
                    cm.OnConnected(pid);
                });
            };

            Cosmic.OnClientDisconnected += pid =>
            {
                _clientNames.TryRemove(pid, out _);
                _clientUserIds.TryRemove(pid, out _);
                h.Dispatcher.Invoke(() =>
                {
                    h.OnDisconnected(pid);
                    cm.OnDisconnected(pid);
                });
            };

            Cosmic.OnOutput += (pid, kind, msg) => { /* output suppressed — wire to console panel here */ };

            Cosmic.OnUserInfo += async (pid, userId, gameId) =>
            {
                if (userId <= 0) return;
                _clientUserIds[pid] = userId;
                try
                {
                    using var http = new System.Net.Http.HttpClient();
                    http.Timeout = System.TimeSpan.FromSeconds(5);
                    var resp = await http.GetStringAsync($"https://users.roblox.com/v1/users/{userId}");
                    using var doc = System.Text.Json.JsonDocument.Parse(resp);
                    if (doc.RootElement.TryGetProperty("name", out var nameProp))
                    {
                        string uname = nameProp.GetString() ?? $"PID {pid}";
                        _clientNames[pid] = uname;
                        h.Dispatcher.Invoke(() =>
                        {
                            h.OnUsernameResolved(pid, uname);
                            cm.OnUsernameResolved(pid, uname);
                        });
                    }
                }
                catch { }
            };

            HotkeyManager.OnAction += act =>
            {
                h.Dispatcher.Invoke(() =>
                {
                    switch (act)
                    {
                        case "Execute":  Editor.ExecuteScript(); break;
                        case "NewTab":   Editor.AddNewTab();     break;
                        case "NextTab":  Editor.NextTab();       break;
                        case "SaveFile": Editor.SaveCurrent();   break;
                        case "OpenFile": Editor.OpenFile();      break;
                        case "Inject":   Home.DoInject();        break;
                    }
                });
            };

            ThemeManager.ThemeChanged += () =>
            {
                h.Dispatcher.Invoke(() =>
                {
                    h.RefreshTheme(); e.RefreshTheme();
                    hub.RefreshTheme(); s.RefreshTheme();
                    cm.RefreshTheme();
                });
            };

            h.Loaded += (_, _) => HotkeyManager.Register(h);
        }

        public static void Shutdown()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;

            try { Editor?.SaveTabsToDisk(); } catch { }

            WheelConfig.Save();
            HotkeyManager.Save();
            HotkeyManager.Unregister();
            DiscordManager.Shutdown();
            Cosmic.Shutdown();

            foreach (Window w in Application.Current.Windows)
            {
                try { w.Close(); } catch { }
            }
            System.Environment.Exit(0);
        }
    }
}
