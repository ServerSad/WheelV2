#nullable disable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Http;

public static class Cosmic
{
    public class Client
    {
        public int    Pid    { get; set; }
        public long   UserId { get; set; }
        public long   GameId { get; set; }
    }

    // ── Events ───────────────────────────────────────────────────────
    public static event Action<int>              OnClientConnected;
    public static event Action<int>              OnClientDisconnected;
    public static event Action<int, string, string> OnOutput;      // pid, kind("print"|"warn"|"error"), message
    public static event Action<int, long, long>  OnUserInfo;       // pid, userId, gameId
    public static event Action<int, string, string> OnModuleSetting; // pid, name, value
    public static event Action                   OnClearConsole;
    public static event Action<int, int, string> OnProgress;      // step, totalSteps, message

    // ── Constants ────────────────────────────────────────────────────
    private const int    WsPort         = 24950;
    private const string DllUrl         = "https://auth.cosmic.best/files/dll";
    private const string InjUrl         = "https://auth.cosmic.best/files/injector";
    private const string SecureEngineUrl = "https://auth.cosmic.best/files/secureengine";
    private const string InfoUrl        = "https://auth.cosmic.best/info";

    // ── State ────────────────────────────────────────────────────────
    private static HttpListener                       _listener;
    private static CancellationTokenSource            _cts;
    private static readonly ConcurrentDictionary<int, _MC> _clients = new();
    private static bool                               _initialized;
    private static int                                _attaching;
    private static volatile bool                      _autoInjectEnabled;
    private static readonly HashSet<int>              _injectedPids = new();
    private static readonly object                    _injectedLock = new();
    private static Thread                             _autoInjectThread;
    private static readonly string[]                  _rbx = { "RobloxPlayerBeta", "Windows10Universal" };
    private static readonly HttpClient                _http = new();

    // ── Public props ─────────────────────────────────────────────────
    public static bool IsRunning        { get; private set; }
    public static int  ClientCount      => _clients.Count;
    public static bool AutoInjectEnabled => _autoInjectEnabled;

    public static string BinDirectory
    {
        get
        {
            string exe = Process.GetCurrentProcess().MainModule?.FileName
                      ?? System.Reflection.Assembly.GetEntryAssembly()?.Location;
            return Path.Combine(Path.GetDirectoryName(exe) ?? ".", "bin");
        }
    }

    // ── Setup / Init / Shutdown ──────────────────────────────────────
    public static async Task Setup()
    {
        string bin = BinDirectory;
        Directory.CreateDirectory(bin);

        OnProgress?.Invoke(1, 4, "Verificando atualizações...");

        string dllHash = null, injHash = null;
        try
        {
            var resp = await _http.GetStringAsync(InfoUrl).ConfigureAwait(false);
            dllHash = _JsonString(resp, "dll_hash");
            injHash = _JsonString(resp, "inj_hash");
        }
        catch { }

        OnProgress?.Invoke(2, 4, "Atualizando binários...");

        string modulePath = Path.Combine(bin, "Module.dll");
        bool needDll = !File.Exists(modulePath);
        if (!needDll && !string.IsNullOrEmpty(dllHash))
            needDll = Sha256File(modulePath) != dllHash;
        if (needDll)
            File.WriteAllBytes(modulePath, await _http.GetByteArrayAsync(DllUrl).ConfigureAwait(false));

        string injPath = Path.Combine(bin, "Injector.exe");
        bool needInj = !File.Exists(injPath);
        if (!needInj && !string.IsNullOrEmpty(injHash))
            needInj = Sha256File(injPath) != injHash;
        if (needInj)
            File.WriteAllBytes(injPath, await _http.GetByteArrayAsync(InjUrl).ConfigureAwait(false));

        OnProgress?.Invoke(3, 4, "Verificando SecureEngine...");

        string sePath = Path.Combine(bin, "SecureEngineSDK64.dll");
        if (!File.Exists(sePath))
            File.WriteAllBytes(sePath, await _http.GetByteArrayAsync(SecureEngineUrl).ConfigureAwait(false));

        OnProgress?.Invoke(4, 4, "Pronto!");
    }

    public static void Initialize()
    {
        if (_initialized) return;
        _cts = new CancellationTokenSource();
        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://127.0.0.1:{WsPort}/");
        _listener.Start();
        IsRunning    = true;
        _initialized = true;
        Task.Run(() => _AcceptLoop(_cts.Token));
        _StartAutoInjectThread();
    }

    public static void Shutdown()
    {
        if (!_initialized) return;
        IsRunning = false; _initialized = false; _autoInjectEnabled = false;
        _cts?.Cancel();
        foreach (var c in _clients.Values)
            try { c.Sock.CloseAsync(WebSocketCloseStatus.NormalClosure, "Shutdown", CancellationToken.None).Wait(1000); } catch { }
        _clients.Clear();
        lock (_injectedLock) _injectedPids.Clear();
        try { _listener?.Stop(); } catch { }
        try { _listener?.Close(); } catch { }
    }

    // ── Attach ───────────────────────────────────────────────────────
    public static int Attach()
    {
        _EnsureInit();
        if (Interlocked.CompareExchange(ref _attaching, 1, 0) != 0)
            throw new InvalidOperationException("Already attaching");
        try
        {
            string bin = BinDirectory;
            string inj = Path.Combine(bin, "Injector.exe");
            if (!File.Exists(inj)) throw new FileNotFoundException("Injector not found");

            var allPids   = GetRobloxProcesses();
            if (allPids.Count == 0) throw new InvalidOperationException("No Roblox instance found");

            var connected = new HashSet<int>(_clients.Keys);
            var toInject  = allPids.Where(p => !connected.Contains(p)).ToList();
            if (toInject.Count == 0) throw new InvalidOperationException("All instances already injected");

            int injected = 0;
            foreach (int pid in toInject)
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd", Arguments = $"/c start \"\" /b Injector.exe {pid}",
                        WorkingDirectory = bin, UseShellExecute = false, CreateNoWindow = true,
                    })?.Dispose();
                    injected++;
                }
                catch { }

            if (injected == 0) throw new InvalidOperationException("Failed to launch injector");
            return injected;
        }
        finally { Interlocked.Exchange(ref _attaching, 0); }
    }

    // ── Clients ──────────────────────────────────────────────────────
    public static List<int>    GetRobloxProcesses()
    {
        var l = new List<int>();
        foreach (var n in _rbx)
            try { foreach (var p in Process.GetProcessesByName(n)) { l.Add(p.Id); p.Dispose(); } } catch { }
        return l;
    }

    public static List<Client> GetClients() =>
        _clients.Values.Select(c => new Client { Pid = c.Pid, UserId = c.UserId, GameId = c.GameId }).ToList();

    public static List<int> GetClientPids() { _EnsureInit(); return _clients.Keys.ToList(); }

    public static long GetClientUserId(int pid) => _clients.TryGetValue(pid, out var c) ? c.UserId : 0;

    public static void KillClient(int pid)
    {
        if (_clients.TryGetValue(pid, out var c))
            try { c.Sock.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(500); } catch { }
        _clients.TryRemove(pid, out _);
        OnClientDisconnected?.Invoke(pid);
    }

    // ── Execute ──────────────────────────────────────────────────────
    public static void        Execute(string script)                { _EnsureInit(); if (_clients.IsEmpty) throw new InvalidOperationException("No clients"); _BroadcastAsync(script).GetAwaiter().GetResult(); }
    public static async Task  ExecuteAsync(string script)           { _EnsureInit(); if (_clients.IsEmpty) throw new InvalidOperationException("No clients"); await _BroadcastAsync(script).ConfigureAwait(false); }
    public static void        Execute(int pid, string script)       { _EnsureInit(); if (!_clients.ContainsKey(pid)) throw new InvalidOperationException("Client not connected"); _SendToAsync(pid, script).GetAwaiter().GetResult(); }
    public static async Task  ExecuteAsync(int pid, string script)  { _EnsureInit(); if (!_clients.ContainsKey(pid)) throw new InvalidOperationException("Client not connected"); await _SendToAsync(pid, script).ConfigureAwait(false); }

    public static void SendToClient(int? pid, string message)
    {
        _EnsureInit();
        if (pid.HasValue) { if (!_clients.ContainsKey(pid.Value)) throw new InvalidOperationException("Client not connected"); _SendToAsync(pid.Value, message).GetAwaiter().GetResult(); }
        else _BroadcastAsync(message).GetAwaiter().GetResult();
    }

    // ── Settings ─────────────────────────────────────────────────────
    public static void SetMaxFps(int fps)               => _Setting("Max-Fps", fps.ToString());
    public static void SetUnlockFps(bool v)             => _Setting("Unlock-Fps", v ? "true" : "false");
    public static void SetAutoExecute(bool v)           => _Setting("Auto-Execute", v ? "true" : "false");
    public static void SetConsoleRedirect(bool v)       => _Setting("Console-Redirect", v ? "true" : "false");
    public static void SetConsoleFilter(string filter)  => _Setting("Console-Filter", filter);

    public static void SendSettingsTo(int pid, bool consoleRedir, string consoleFilter)
    {
        _SendToAsync(pid, $"{{\"Name\":\"Console-Redirect\",\"Value\":\"{(consoleRedir ? "true" : "false")}\"}}" ).GetAwaiter().GetResult();
        if (!string.IsNullOrEmpty(consoleFilter))
            _SendToAsync(pid, $"{{\"Name\":\"Console-Filter\",\"Value\":\"{consoleFilter}\"}}").GetAwaiter().GetResult();
    }

    // ── Misc ─────────────────────────────────────────────────────────
    public static void Kill(int pid)
    {
        using var p = Process.Start(new ProcessStartInfo { FileName = "taskkill", Arguments = $"/F /PID {pid}", UseShellExecute = false, CreateNoWindow = true });
        p?.WaitForExit(5000);
    }

    public static int KillAllRoblox()
    {
        var pids = GetRobloxProcesses();
        foreach (int pid in pids) try { Kill(pid); } catch { }
        return pids.Count;
    }

    public static void SetAutoInject(bool enabled) => _autoInjectEnabled = enabled;

    public static string GetAttachStatusMessage(int code) => code switch
    {
        6  => "Success",
        -1 => "Initialization failure",
        0  => "Failed to open Roblox process",
        1  => "Roblox version mismatch",
        2  => "Module DLL not found or corrupt",
        3  => "Memory operation failed",
        4  => "PDB download failed",
        5  => "Injection timeout",
        _  => $"Unknown exit code: {code}",
    };

    // ── Internals ────────────────────────────────────────────────────
    private class _MC { public int Pid; public WebSocket Sock; public long UserId; public long GameId; }

    private static string Sha256File(string path)
    {
        using var sha = SHA256.Create();
        using var fs  = File.OpenRead(path);
        var hash = sha.ComputeHash(fs);
        var sb = new StringBuilder(hash.Length * 2);
        foreach (byte b in hash) sb.Append(b.ToString("x2"));
        return sb.ToString();
    }

    private static void _StartAutoInjectThread()
    {
        if (_autoInjectThread?.IsAlive == true) return;
        _autoInjectThread = new Thread(() =>
        {
            var last = new HashSet<int>(GetRobloxProcesses());
            while (_initialized)
            {
                Thread.Sleep(2000);
                var curr = new HashSet<int>(GetRobloxProcesses());
                if (_autoInjectEnabled)
                {
                    var newPids = curr.Where(p => !last.Contains(p)).ToList();
                    if (newPids.Count > 0)
                    {
                        List<int> trulyNew;
                        lock (_injectedLock)
                        {
                            trulyNew = newPids.Where(p => !_injectedPids.Contains(p)).ToList();
                            foreach (int p in trulyNew) _injectedPids.Add(p);
                        }
                        if (trulyNew.Count > 0)
                        {
                            string bin = BinDirectory, inj = Path.Combine(bin, "Injector.exe");
                            if (File.Exists(inj))
                                foreach (int pid in trulyNew)
                                    try { Process.Start(new ProcessStartInfo { FileName = "cmd", Arguments = $"/c start \"\" /b Injector.exe {pid}", WorkingDirectory = bin, UseShellExecute = false, CreateNoWindow = true })?.Dispose(); } catch { }
                        }
                    }
                }
                lock (_injectedLock) _injectedPids.RemoveWhere(p => !curr.Contains(p));
                last = curr;
            }
        }) { IsBackground = true, Name = "CosmicAutoInject" };
        _autoInjectThread.Start();
    }

    private static async Task _AcceptLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && IsRunning)
        {
            try
            {
                var ctx = await _listener.GetContextAsync().ConfigureAwait(false);
                if (!ctx.Request.IsWebSocketRequest) { ctx.Response.StatusCode = 400; ctx.Response.Close(); continue; }
                if (!int.TryParse(ctx.Request.Headers["process-id"], out int pid)) { ctx.Response.StatusCode = 400; ctx.Response.Close(); continue; }
                var ws = await ctx.AcceptWebSocketAsync(null).ConfigureAwait(false);
                var c  = new _MC { Pid = pid, Sock = ws.WebSocket };
                _clients[pid] = c;
                OnClientConnected?.Invoke(pid);
                _ = Task.Run(() => _Handle(c, ct));
            }
            catch (ObjectDisposedException) { break; }
            catch (HttpListenerException) { break; }
            catch { }
        }
    }

    private static async Task _Handle(_MC c, CancellationToken ct)
    {
        var buf = new byte[8192];
        try
        {
            while (c.Sock.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var r = await c.Sock.ReceiveAsync(new ArraySegment<byte>(buf), ct).ConfigureAwait(false);
                if (r.MessageType == WebSocketMessageType.Close) break;
                if (r.MessageType == WebSocketMessageType.Text)
                {
                    string msg;
                    if (r.EndOfMessage) msg = Encoding.UTF8.GetString(buf, 0, r.Count);
                    else { using var ms = new MemoryStream(); ms.Write(buf, 0, r.Count); while (!r.EndOfMessage) { r = await c.Sock.ReceiveAsync(new ArraySegment<byte>(buf), ct).ConfigureAwait(false); ms.Write(buf, 0, r.Count); } msg = Encoding.UTF8.GetString(ms.ToArray()); }
                    _Parse(c, msg);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        catch { }
        finally { _clients.TryRemove(c.Pid, out _); OnClientDisconnected?.Invoke(c.Pid); try { c.Sock.Dispose(); } catch { } }
    }

    private static void _Parse(_MC c, string m)
    {
        if (string.IsNullOrEmpty(m) || m[0] != '{') return;
        try
        {
            if (m.Contains("\"UserId\"") && m.Contains("\"GameId\""))
            {
                c.UserId = _JsonLong(m, "UserId");
                c.GameId = _JsonLong(m, "GameId");
                OnUserInfo?.Invoke(c.Pid, c.UserId, c.GameId);
                return;
            }
            string type = _JsonString(m, "Type");
            switch (type)
            {
                case "Setting":
                    string sn = _JsonString(m, "Name"), sv = _JsonString(m, "Value");
                    if (sn != null) OnModuleSetting?.Invoke(c.Pid, sn, sv);
                    break;
                case "Output":
                    int    status = _JsonInt(m, "Status");
                    string text   = _JsonString(m, "Message");
                    string kind   = status == 2 ? "error" : status == 1 ? "warn" : "print";
                    if (text != null) OnOutput?.Invoke(c.Pid, kind, text);
                    break;
                case "ClearConsole":
                    OnClearConsole?.Invoke();
                    break;
                default:
                    if (m.Contains("\"Status\"") && m.Contains("\"Message\""))
                    {
                        int s2 = _JsonInt(m, "Status"); string msg2 = _JsonString(m, "Message");
                        string k2 = s2 == 2 ? "error" : s2 == 1 ? "warn" : "print";
                        if (msg2 != null) OnOutput?.Invoke(c.Pid, k2, msg2);
                    }
                    break;
            }
        }
        catch { }
    }

    private static async Task _BroadcastAsync(string msg)
    {
        var b = Encoding.UTF8.GetBytes(msg); var seg = new ArraySegment<byte>(b);
        var tasks = new List<Task>();
        foreach (var c in _clients.Values.ToArray())
            if (c.Sock.State == WebSocketState.Open)
                tasks.Add(Task.Run(async () => { try { await c.Sock.SendAsync(seg, WebSocketMessageType.Text, true, CancellationToken.None).ConfigureAwait(false); } catch { } }));
        if (tasks.Count > 0) await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private static async Task _SendToAsync(int pid, string msg)
    {
        if (_clients.TryGetValue(pid, out var c) && c.Sock.State == WebSocketState.Open)
        {
            var b = Encoding.UTF8.GetBytes(msg);
            await c.Sock.SendAsync(new ArraySegment<byte>(b), WebSocketMessageType.Text, true, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private static void _Setting(string n, object v)
    {
        _EnsureInit();
        string j = v is bool b ? $"{{\"Name\":\"{n}\",\"Value\":{(b ? "true" : "false")}}}"
                                : $"{{\"Name\":\"{n}\",\"Value\":\"{v}\"}}";
        _BroadcastAsync(j).GetAwaiter().GetResult();
    }

    private static void _EnsureInit() { if (!_initialized) throw new InvalidOperationException("Cosmic.Initialize() must be called first."); }

    private static string _JsonString(string json, string key)
    {
        string s = $"\"{key}\""; int i = json.IndexOf(s, StringComparison.Ordinal); if (i < 0) return null;
        i = json.IndexOf(':', i + s.Length); if (i < 0) return null;
        i = json.IndexOf('"', i + 1); if (i < 0) return null;
        int e = json.IndexOf('"', i + 1); if (e < 0) return null;
        return json.Substring(i + 1, e - i - 1).Replace("\\n", "\n").Replace("\\r", "\r").Replace("\\t", "\t").Replace("\\\"", "\"").Replace("\\\\", "\\");
    }

    private static int _JsonInt(string json, string key)
    {
        string s = $"\"{key}\""; int i = json.IndexOf(s, StringComparison.Ordinal); if (i < 0) return 0;
        i = json.IndexOf(':', i + s.Length); if (i < 0) return 0; i++;
        while (i < json.Length && (json[i] == ' ' || json[i] == '\t')) i++;
        int st = i; while (i < json.Length && (char.IsDigit(json[i]) || json[i] == '-')) i++;
        return int.TryParse(json.Substring(st, i - st), out int v) ? v : 0;
    }

    private static long _JsonLong(string json, string key)
    {
        string s = $"\"{key}\""; int i = json.IndexOf(s, StringComparison.Ordinal); if (i < 0) return 0;
        i = json.IndexOf(':', i + s.Length); if (i < 0) return 0; i++;
        while (i < json.Length && (json[i] == ' ' || json[i] == '\t')) i++;
        int st = i; while (i < json.Length && (char.IsDigit(json[i]) || json[i] == '-')) i++;
        return long.TryParse(json.Substring(st, i - st), out long v) ? v : 0;
    }
}
