using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using WinPanel.Model;
using WinPanel.Panel;
using WinPanel.Services;

namespace WinPanel;

/// <summary>Il "cervello" lato PC: esegue le azioni dei pulsanti e invia al pannello stato, volume, brano,
/// statistiche, ora e notifiche.</summary>
public sealed class Agent
{
    AppConfig _config;
    public AppConfig Config => _config;
    public PanelLink Link { get; }
    public MediaWatcher Media { get; } = new();
    public NotificationBridge Notifications { get; } = new();
    public ClaudeMonitor Claude { get; } = new();
    int _claudePending;
    readonly ActionRunner _runner;
    readonly StatsCollector _stats = new();
    readonly Dictionary<string, string> _sentState = new();
    readonly Dictionary<string, JsonObject> _customState = new();   // impostato via API locale
    readonly List<PanelNotification> _recent = new();
    int _lastVol = -1;
    bool _lastMute, _lastMic;
    string _lastFg = "";
    bool _autoSwitched;
    Timer? _fast, _slow;

    public event Action? ConfigChanged;   // cambiato dal pannello (tema, luminosita')

    public Agent(AppConfig cfg)
    {
        _config = cfg;
        _runner = new ActionRunner(Media);
        Link = new PanelLink(() => _config);
        _runner.AudioChanged += () => _ = PushVolume(true);
        Link.Pressed += OnPressed;
        Link.Command += OnCommand;
        Link.Connected += OnConnected;
        Link.PanelSettings += OnPanelSettings;
        Link.NotificationDismissed += id => Notifications.Dismiss(id);
        Media.Changed += m => _ = PushMedia(m);
        Notifications.Received += OnNotification;
        Notifications.Removed += id => _ = Link.SendAsync(new JsonObject { ["t"] = "notify_clear", ["id"] = id });
        Notifications.HttpCommand += OnHttp;
        Notifications.ClaudeHook += Claude.OnHook;
        Notifications.ClaudeStatusLine = Claude.OnStatusLine;
        Claude.Changed += () => _ = PushClaude();
        Claude.Waiting += OnClaudeWaiting;
    }

    public async Task StartAsync()
    {
        Link.Start();
        await Media.StartAsync();
        await Notifications.StartAsync(_config.HttpPort, _config.ForwardNotifications);
        _ = Task.Run(() => Claude.ScanUsage(true));
        _fast = new Timer(_ => SafeTick(FastTick), null, 1000, 1000);
        _slow = new Timer(_ => SafeTick(SlowTick), null, 2000, 2000);
    }

    public void Stop()
    {
        _fast?.Dispose();
        _slow?.Dispose();
        Link.Stop();
    }

    /// <summary>Nuova configurazione dall'editor: la salva e la sincronizza con il pannello.</summary>
    public async Task ApplyConfigAsync(AppConfig cfg)
    {
        _config = cfg;
        cfg.Save();
        lock (_sentState) _sentState.Clear();
        await Link.SyncAsync(false);
        await PushState(true);
    }

    static void SafeTick(Func<Task> f)
    {
        try { f().Wait(); } catch (Exception ex) { Debug.WriteLine(ex); }
    }

    // ------------------------------------------------------------------ eventi dal pannello

    void OnPressed(string id, string page, bool isLong)
    {
        var b = _config.FindButton(id);
        if (b == null)
        {
            Log.Write($"Pulsante sconosciuto: {id} (configurazione da sincronizzare?)");
            return;
        }
        var a = isLong && b.LongAction.Type != ActionType.None ? b.LongAction : b.Action;
        Log.Write($"Pulsante \"{b.Label}\"{(isLong ? " (lungo)" : "")}: {a.Summary}");
        _ = _runner.RunAsync(a).ContinueWith(async _ =>
        {
            await Task.Delay(700);
            await PushState(false);
        });
    }

    void OnCommand(string cmd, int? v)
    {
        switch (cmd)
        {
            case "media.playpause": _ = Media.CommandAsync("PlayPause"); break;
            case "media.next": _ = Media.CommandAsync("Next"); break;
            case "media.prev": _ = Media.CommandAsync("Prev"); break;
            case "volume.set":
                if (v.HasValue) AudioControl.SetVolume(v.Value);
                _lastVol = v ?? _lastVol;   // non si rimanda indietro lo stesso valore
                break;
            case "volume.mute": AudioControl.ToggleMute(); _ = PushVolume(true); break;
            case "mic.mute": AudioControl.ToggleMute(mic: true); _ = PushVolume(true); break;
        }
    }

    void OnPanelSettings(JsonObject o)
    {
        if (o["theme"]?.GetValue<string>() is { } th) _config.Theme = th;
        if (o["brightness"] != null) _config.Brightness = o["brightness"]!.GetValue<int>();
        if (o["dim_after"] != null) _config.DimAfter = o["dim_after"]!.GetValue<int>();
        if (o["dim_level"] != null) _config.DimLevel = o["dim_level"]!.GetValue<int>();
        _config.Save();
        ConfigChanged?.Invoke();
    }

    async void OnConnected()
    {
        try
        {
            lock (_sentState) _sentState.Clear();
            _lastVol = -1;
            await PushTime();
            await PushVolume(true);
            await PushMedia(Media.Current);
            await PushStats();
            await PushState(true);
            await Link.SendAsync(Claude.Snapshot());
            foreach (var n in _recent.ToList()) await SendNotification(n);
            _lastFg = "";
            await CheckFirmwareAsync();
        }
        catch (Exception ex) { Log.Write($"Invio iniziale: {ex.Message}"); }
    }

    // ------------------------------------------------------------------ notifiche e API locale

    void OnNotification(PanelNotification n)
    {
        lock (_recent)
        {
            _recent.Add(n);
            if (_recent.Count > 10) _recent.RemoveAt(0);
        }
        _ = SendNotification(n);
    }

    Task SendNotification(PanelNotification n) => Link.SendAsync(new JsonObject
    {
        ["t"] = "notify", ["id"] = n.Id, ["app"] = Trim(n.App, 30), ["title"] = Trim(n.Title, 78), ["body"] = Trim(n.Body, 198), ["ts"] = n.Ts,
    });

    static string Trim(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    void OnHttp(string path, Dictionary<string, string> q)
    {
        switch (path)
        {
            case "sync":
                _ = Link.SyncAsync(true);
                break;
            case "page" when q.TryGetValue("id", out var id):
                _ = Link.SendAsync(new JsonObject { ["t"] = "page", ["id"] = id });
                break;
            case "state" when q.TryGetValue("id", out var bid):
                var o = new JsonObject();
                if (q.TryGetValue("on", out var on)) o["on"] = on is "1" or "true" or "on";
                foreach (var k in new[] { "label", "sub", "badge" })
                    if (q.TryGetValue(k, out var val)) o[k] = val;
                lock (_customState) _customState[bid] = o;
                _ = PushState(false);
                break;
        }
    }

    // ------------------------------------------------------------------ invii periodici

    async Task FastTick()
    {
        if (!Link.IsConnected) return;
        await PushVolume(false);
        if (_config.AutoPageSwitch) await CheckForeground();
    }

    int _slowCount;

    async Task SlowTick()
    {
        if (!Link.IsConnected) return;
        _slowCount++;
        await PushStats();
        await PushState(false);
        Claude.ScanUsage();   // al massimo ogni 30 s; avvisa se cambia
        if (_slowCount % 300 == 0) await PushTime();   // ogni 10 minuti
    }

    Task PushTime()
    {
        var now = DateTimeOffset.Now;
        return Link.SendAsync(new JsonObject
        {
            ["t"] = "time", ["epoch"] = now.ToUnixTimeSeconds(), ["tz"] = (int)now.Offset.TotalSeconds,
        });
    }

    async Task PushVolume(bool force)
    {
        int v = AudioControl.GetVolume();
        bool m = AudioControl.GetMute(), mic = AudioControl.GetMute(true);
        if (!force && v == _lastVol && m == _lastMute && mic == _lastMic) return;
        bool muteChanged = m != _lastMute || mic != _lastMic;
        _lastVol = v; _lastMute = m; _lastMic = mic;
        await Link.SendAsync(new JsonObject { ["t"] = "volume", ["v"] = v, ["mute"] = m, ["mic_mute"] = mic });
        if (muteChanged || force) await PushState(false);
    }

    Task PushMedia(MediaInfo? m) => Link.SendAsync(m == null
        ? new JsonObject { ["t"] = "media" }
        : new JsonObject
        {
            ["t"] = "media", ["title"] = Trim(m.Title, 94), ["artist"] = Trim(m.Artist, 62), ["album"] = Trim(m.Album, 62),
            ["app"] = Trim(m.App, 30), ["playing"] = m.Playing, ["pos"] = m.Pos, ["dur"] = m.Dur,
        });

    async Task PushStats()
    {
        var s = _stats.Sample();
        await Link.SendAsync(new JsonObject
        {
            ["t"] = "stats", ["cpu"] = s.Cpu, ["ram"] = s.Ram, ["gpu"] = s.Gpu, ["disk"] = s.Disk,
            ["up"] = Math.Round(s.Up), ["down"] = Math.Round(s.Down), ["ram_used"] = s.RamUsedMb, ["ram_total"] = s.RamTotalMb,
            ["uptime"] = s.Uptime, ["host"] = Environment.MachineName,
        });
    }

    /// <summary>Stato dei pulsanti: programma aperto, muto, volume; si inviano solo le differenze.</summary>
    async Task PushState(bool all)
    {
        var buttons = _config.PanelPages.Where(p => p.Type is "grid" or "claude").SelectMany(p => p.Buttons).ToList();
        var items = new JsonObject();
        Process[]? procs = null;
        int vol = AudioControl.GetVolume();
        foreach (var b in buttons)
        {
            JsonObject? st = null;
            switch (b.StateSource)
            {
                case "running" when b.Action.Type == ActionType.Launch && b.Action.Path != "":
                    procs ??= Process.GetProcesses();
                    st = new JsonObject { ["on"] = WindowTools.IsRunning(WindowTools.ProcessNameFor(b.Action.Path), procs) };
                    break;
                case "mute": st = new JsonObject { ["on"] = AudioControl.GetMute() }; break;
                case "micmute": st = new JsonObject { ["on"] = AudioControl.GetMute(true) }; break;
                case "volume": st = new JsonObject { ["sub"] = $"{vol}%" }; break;
            }
            lock (_customState)
                if (_customState.TryGetValue(b.Id, out var cs))
                {
                    st ??= new JsonObject();
                    foreach (var kv in cs) st[kv.Key] = kv.Value?.DeepClone();
                }
            if (st == null) continue;
            var json = st.ToJsonString();
            lock (_sentState)
            {
                if (!all && _sentState.TryGetValue(b.Id, out var prev) && prev == json) continue;
                _sentState[b.Id] = json;
            }
            items[b.Id] = st;
        }
        if (procs != null) foreach (var p in procs) p.Dispose();
        if (items.Count > 0) await Link.SendAsync(new JsonObject { ["t"] = "state", ["items"] = items });
    }

    string _lastAutoPage = "";

    /// <summary>Pagina per il programma in primo piano: prima le voci "title:testo" (contenuto nel titolo della finestra,
    /// per le app web che hanno il processo del browser), poi i nomi di processo.</summary>
    async Task CheckForeground()
    {
        var fg = WindowTools.ForegroundProcess();
        var title = WindowTools.ForegroundTitle();
        var key = fg + "|" + title;
        if (key == _lastFg || fg == "" || fg.Equals("WinPanel", StringComparison.OrdinalIgnoreCase)) return;
        _lastFg = key;
        var pages = _config.PanelPages.ToList();
        var page = pages.FirstOrDefault(p => p.AutoApps.Any(a => a.StartsWith("title:", StringComparison.OrdinalIgnoreCase) &&
                                                              a.Length > 6 && title.Contains(a[6..].Trim(), StringComparison.OrdinalIgnoreCase)))
                   ?? pages.FirstOrDefault(p => p.AutoApps.Any(a => a.Equals(fg, StringComparison.OrdinalIgnoreCase)));
        if (page != null)
        {
            _autoSwitched = true;
            if (page.Id == _lastAutoPage) return;   // il titolo cambia spesso (es. brano): stessa pagina, nessun invio
            _lastAutoPage = page.Id;
            await Link.SendAsync(new JsonObject { ["t"] = "page", ["id"] = page.Id });
        }
        else if (_autoSwitched && _config.PanelPages.Any(p => p.Id == _config.DefaultPageId))
        {
            _autoSwitched = false;
            _lastAutoPage = "";
            await Link.SendAsync(new JsonObject { ["t"] = "page", ["id"] = _config.DefaultPageId });
        }
    }

    public Task RunActionAsync(ActionDef a) => _runner.RunAsync(a);

    // ------------------------------------------------------------------ aggiornamento automatico del firmware

    readonly HashSet<string> _fwTried = new();   // un tentativo per pannello e versione a sessione

    /// <summary>Messaggio da mostrare all'utente (notifica di Windows): titolo, testo.</summary>
    public event Action<string, string>? UserNotice;

    async Task CheckFirmwareAsync()
    {
        var info = Link.Info;
        if (!_config.AutoUpdateFirmware || info == null) return;
        var fw = FirmwareImage.FindLatest();
        if (fw == null || !fw.Project.Equals("winpanel", StringComparison.OrdinalIgnoreCase)) return;
        if (FirmwareImage.Compare(fw.Version, info.Fw) <= 0) return;
        if (!_fwTried.Add($"{info.Id}:{fw.Version}")) return;
        if (info.Via == "ble")
        {
            Log.Write($"Firmware {fw.Version} disponibile (pannello {info.Fw}): collega il pannello via USB o WiFi per aggiornarlo");
            UserNotice?.Invoke("Aggiornamento del pannello", $"È disponibile il firmware {fw.Version} (il pannello ha {info.Fw}). " +
                                                            "Collegalo via USB o WiFi per l'aggiornamento automatico.");
            return;
        }
        Log.Write($"Aggiornamento automatico del pannello {info.Name}: {info.Fw} -> {fw.Version} via {Link.Channel}");
        UserNotice?.Invoke("Aggiornamento del pannello", $"Aggiornamento di {info.Name} da {info.Fw} a {fw.Version} in corso...");
        int last = -1;
        try
        {
            await Link.UpdateFirmwareAsync(fw.Data, new Progress<int>(p =>
            {
                if (p / 25 == last) return;
                last = p / 25;
                Log.Write($"Aggiornamento del firmware: {p}%");
            }));
            Log.Write("Firmware inviato: il pannello si riavvia");
            UserNotice?.Invoke("Aggiornamento del pannello", $"{info.Name} aggiornato a {fw.Version}: si sta riavviando.");
        }
        catch (Exception ex)
        {
            Log.Write($"Aggiornamento automatico non riuscito: {ex.Message}");
            UserNotice?.Invoke("Aggiornamento del pannello", $"Aggiornamento non riuscito: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------ Claude Code

    /// <summary>Gli hook arrivano a raffica (un PreToolUse per ogni strumento): si invia al massimo ogni 300 ms.</summary>
    async Task PushClaude()
    {
        if (System.Threading.Interlocked.Exchange(ref _claudePending, 1) == 1) return;
        await Task.Delay(300);
        System.Threading.Interlocked.Exchange(ref _claudePending, 0);
        await Link.SendAsync(Claude.Snapshot());
    }

    void OnClaudeWaiting(string project, string message)
    {
        if (_config.ClaudeNotify)
            _ = SendNotification(new PanelNotification("claude", "Claude Code" + (project != "" ? " · " + project : ""),
                "Aspetta una tua risposta", message, DateTimeOffset.Now.ToUnixTimeSeconds()));
        var page = _config.PanelPages.FirstOrDefault(p => p.Type == "claude");
        if (_config.ClaudeAutoPage && page != null)
            _ = Link.SendAsync(new JsonObject { ["t"] = "page", ["id"] = page.Id });
    }
}
