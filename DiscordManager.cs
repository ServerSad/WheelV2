#nullable disable
using System;
using DiscordRPC;
using DiscordRPC.Logging;

namespace WheelExec
{
    public static class DiscordManager
    {
        private const string APP_ID = "1484736035823812699";

        private static DiscordRpcClient _client;
        private static bool _enabled = false;
        private static readonly object _lock = new();

        private static string   _currentPage  = "home";
        private static string   _currentTab   = "";
        private static int      _clientCount  = 0;
        private static DateTime _startTime    = DateTime.UtcNow;

        public static bool IsEnabled => _enabled;

        public static void Enable()
        {
            lock (_lock)
            {
                if (_enabled) return;
                try
                {
                    _client = new DiscordRpcClient(APP_ID) { Logger = new NullLogger() };
                    _client.Initialize();
                    _enabled    = true;
                    _startTime  = DateTime.UtcNow;
                    Update();
                }
                catch { _enabled = false; }
            }
        }

        public static void Disable()
        {
            lock (_lock)
            {
                if (!_enabled) return;
                try { _client?.ClearPresence(); _client?.Dispose(); }
                catch { }
                _client  = null;
                _enabled = false;
            }
        }

        public static void SetPage(string page)        { _currentPage = page;    Update(); }
        public static void SetTab(string tabName)      { _currentTab  = tabName; Update(); }
        public static void SetClientCount(int count)   { _clientCount = count;   Update(); }

        public static void Update()
        {
            if (!_enabled || _client == null) return;
            try
            {
                string details, state;

                if (WheelConfig.Current.DiscordCustom &&
                    (!string.IsNullOrWhiteSpace(WheelConfig.Current.DiscordCustomLine1) ||
                     !string.IsNullOrWhiteSpace(WheelConfig.Current.DiscordCustomLine2)))
                {
                    details = string.IsNullOrWhiteSpace(WheelConfig.Current.DiscordCustomLine1)
                                ? BuildAutoDetails()
                                : WheelConfig.Current.DiscordCustomLine1;

                    state   = string.IsNullOrWhiteSpace(WheelConfig.Current.DiscordCustomLine2)
                                ? BuildAutoState()
                                : WheelConfig.Current.DiscordCustomLine2;
                }
                else
                {
                    details = BuildAutoDetails();
                    state   = BuildAutoState();
                }

                _client.SetPresence(new RichPresence
                {
                    Details    = details,
                    State      = state,
                    Timestamps = new Timestamps { Start = _startTime },
                    Assets     = new Assets
                    {
                        LargeImageKey  = "wheel_logo",
                        LargeImageText = "Wheel Exec w/Cosmic",
                        SmallImageKey  = _clientCount > 0 ? "connected" : "idle",
                        SmallImageText = _clientCount > 0 ? "Connected"  : "Idle"
                    }
                });
            }
            catch { }
        }

        private static string BuildAutoDetails() =>
            _clientCount > 0
                ? $"> {_clientCount} client{(_clientCount > 1 ? "s" : "")} connected"
                : "No clients connected";

        private static string BuildAutoState() => _currentPage switch
        {
            "editor" => string.IsNullOrEmpty(_currentTab) ? "Editing a script" : $"Editing: {_currentTab}",
            "hub"    => "Browsing on ScriptBlox",
            _        => "On the home screen"
        };

        public static void Shutdown() => Disable();
    }
}
