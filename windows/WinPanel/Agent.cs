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
    public WebPanel Web { get; }
    JsonObject? _lastStats;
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
        Web = new WebPanel(() => _config) { ArtProvider = () => Media.Art };
        Web.Pressed += OnPressed;
        Web.Command += (c, v) => OnCommand(c, v, true);
        Web.NotificationDismissed += OnDismiss;
        Web.ClientConnected += OnWebClient;
        _runner.AudioChanged += () => _ = PushVolume(true);
        Link.Pressed += OnPressed;
        Link.Command += (c, v) => OnCommand(c, v, false);
        Link.Connected += OnConnected;
        Link.PanelSettings += OnPanelSettings;
        Link.NotificationDismissed += OnDismiss;
        Media.Changed += m => _ = PushMedia(m);
        Notifications.Received += OnNotification;
        Notifications.Removed += id =>
        {
            lock (_recent) _recent.RemoveAll(n => n.Id == id);
            _ = Out(new JsonObject { ["t"] = "notify_clear", ["id"] = id });
        };
        Notifications.HttpCommand += OnHttp;
        Notifications.Screenshot = () => Link.CaptureScreenAsync();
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
        RestartWeb();
        _ = Task.Run(() => Claude.ScanUsage(true));
        _fast = new Timer(_ => SafeTick(FastTick), null, 1000, 1000);
        _slow = new Timer(_ => SafeTick(SlowTick), null, 2000, 2000);
    }

    public void Stop()
    {
        _fast?.Dispose();
        _slow?.Dispose();
        Link.Stop();
        Web.Stop();
    }

    /// <summary>Nuova configurazione dall'editor: la salva e la sincronizza con il pannello.</summary>
    public async Task ApplyConfigAsync(AppConfig cfg)
    {
        // il pannello web si imposta dalla finestra del pannello, direttamente sulla configurazione attiva
        cfg.WebEnabled = _config.WebEnabled;
        cfg.WebPort = _config.WebPort;
        cfg.WebKey = _config.WebKey;
        cfg.AutoPageSwitch = _config.AutoPageSwitch;
        cfg.Language = _config.Language;   // si cambia dalla barra in alto o dalla finestra del pannello
        _config = cfg;
        cfg.Save();
        lock (_sentState) _sentState.Clear();
        Web.ConfigChanged();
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
            Log.Write(Loc.T($"Pulsante sconosciuto: {id} (configurazione da sincronizzare?)", $"Unknown button: {id} (configuration to sync?)"));
            return;
        }
        var a = isLong && b.LongAction.Type != ActionType.None ? b.LongAction : b.Action;
        Log.Write(Loc.T($"Pulsante \"{b.Label}\"{(isLong ? " (lungo)" : "")}: {a.Summary}", $"Button \"{b.Label}\"{(isLong ? " (long)" : "")}: {a.Summary}"));
        _ = _runner.RunAsync(a).ContinueWith(async _ =>
        {
            await Task.Delay(700);
            await PushState(false);
        });
    }

    /// <summary>Avvia o ferma il pannello web secondo la configurazione (codice generato al primo avvio).</summary>
    public void RestartWeb()
    {
        if (!_config.WebEnabled) { Web.Stop(); return; }
        if (_config.WebKey == "")
        {
            _config.WebKey = WebPanel.NewKey();
            _config.Save();
        }
        Web.Start(_config.WebPort, _config.WebKey);
    }

    /// <summary>Invia un messaggio al pannello e ai dispositivi del pannello web.</summary>
    Task Out(JsonObject msg)
    {
        Web.Broadcast(msg);
        return Link.SendAsync(msg);
    }

    /// <summary>Pagina scelta nell'editor: la mostrano il pannello e i dispositivi del pannello web.</summary>
    public Task ShowPageAsync(string id) => Out(new JsonObject { ["t"] = "page", ["id"] = id, ["src"] = "editor" });

    bool AnyClient => Link.IsConnected || Web.HasClients;

    void OnDismiss(string? id)
    {
        Notifications.Dismiss(id);
        lock (_recent)
        {
            if (id == null) _recent.Clear();
            else _recent.RemoveAll(n => n.Id == id);
        }
        // anche gli altri dispositivi tolgono la notifica
        var m = new JsonObject { ["t"] = "notify_clear" };
        if (id != null) m["id"] = id;
        _ = Out(m);
    }

    /// <summary>Nuovo dispositivo del pannello web: tutto lo stato attuale, solo a lui.</summary>
    async void OnWebClient(Func<JsonObject, Task> send)
    {
        try
        {
            var now = DateTimeOffset.Now;
            await send(new JsonObject { ["t"] = "time", ["epoch"] = now.ToUnixTimeSeconds(), ["tz"] = (int)now.Offset.TotalSeconds });
            await send(new JsonObject
            {
                ["t"] = "volume", ["v"] = AudioControl.GetVolume(), ["mute"] = AudioControl.GetMute(), ["mic_mute"] = AudioControl.GetMute(true),
            });
            await send(MediaMessage(Media.Current));
            if (_lastStats != null) await send(_lastStats);
            var items = ComputeState(true, false);
            if (items.Count > 0) await send(new JsonObject { ["t"] = "state", ["items"] = items });
            await send(Claude.Snapshot());
            List<PanelNotification> recent;
            lock (_recent) recent = _recent.ToList();
            foreach (var n in recent) await send(NotificationMessage(n));
        }
        catch (Exception ex) { Log.Write(Loc.T($"Pannello web, invio iniziale: {ex.Message}", $"Web panel, initial send: {ex.Message}")); }
    }

    void OnCommand(string cmd, int? v, bool fromWeb)
    {
        switch (cmd)
        {
            case "media.playpause": _ = Media.CommandAsync("PlayPause"); break;
            case "media.next": _ = Media.CommandAsync("Next"); break;
            case "media.prev": _ = Media.CommandAsync("Prev"); break;
            case "volume.set":
                if (v.HasValue) AudioControl.SetVolume(v.Value);
                if (!fromWeb) _lastVol = v ?? _lastVol;   // non si rimanda al pannello lo stesso valore (la webapp lo ignora mentre trascina)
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
        Web.ConfigChanged();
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
            // lingua (e tema) anche se la configurazione non e' cambiata: un pannello appena aggiornato non la conosce
            await Link.SendSettingsAsync(_config);
            List<PanelNotification> recent;
            lock (_recent) recent = _recent.ToList();
            foreach (var n in recent) await Link.SendAsync(NotificationMessage(n));
            _lastFg = "";
            await CheckFirmwareAsync();
        }
        catch (Exception ex) { Log.Write(Loc.T($"Invio iniziale: {ex.Message}", $"Initial send: {ex.Message}")); }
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

    Task SendNotification(PanelNotification n) => Out(NotificationMessage(n));

    static JsonObject NotificationMessage(PanelNotification n) => new()
    {
        ["t"] = "notify", ["id"] = n.Id, ["app"] = Trim(n.App, 30), ["title"] = Trim(n.Title, 78), ["body"] = Trim(n.Body, 198), ["ts"] = n.Ts,
    };

    static string Trim(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    void OnHttp(string path, Dictionary<string, string> q)
    {
        switch (path)
        {
            case "sync":
                _ = Link.SyncAsync(true);
                break;
            case "page" when q.TryGetValue("id", out var id):
                _ = Out(new JsonObject { ["t"] = "page", ["id"] = id });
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
        if (!AnyClient) return;
        await PushVolume(false);
        if (_config.AutoPageSwitch) await CheckForeground();
    }

    int _slowCount;

    async Task SlowTick()
    {
        if (!AnyClient) return;
        _slowCount++;
        await PushStats();
        await PushState(false);
        Claude.ScanUsage();   // al massimo ogni 30 s; avvisa se cambia
        if (_slowCount % 300 == 0) await PushTime();   // ogni 10 minuti
    }

    Task PushTime()
    {
        var now = DateTimeOffset.Now;
        return Out(new JsonObject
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
        await Out(new JsonObject { ["t"] = "volume", ["v"] = v, ["mute"] = m, ["mic_mute"] = mic });
        if (muteChanged || force) await PushState(false);
    }

    Task PushMedia(MediaInfo? m) => Out(MediaMessage(m));

    static JsonObject MediaMessage(MediaInfo? m) => m == null
        ? new JsonObject { ["t"] = "media" }
        : new JsonObject
        {
            ["t"] = "media", ["title"] = Trim(m.Title, 94), ["artist"] = Trim(m.Artist, 62), ["album"] = Trim(m.Album, 62),
            ["app"] = Trim(m.App, 30), ["playing"] = m.Playing, ["pos"] = m.Pos, ["dur"] = m.Dur, ["art"] = m.ArtId,
        };

    async Task PushStats()
    {
        var s = _stats.Sample();
        var msg = new JsonObject
        {
            ["t"] = "stats", ["cpu"] = s.Cpu, ["ram"] = s.Ram, ["gpu"] = s.Gpu, ["disk"] = s.Disk,
            ["up"] = Math.Round(s.Up), ["down"] = Math.Round(s.Down), ["ram_used"] = s.RamUsedMb, ["ram_total"] = s.RamTotalMb,
            ["uptime"] = s.Uptime, ["host"] = Environment.MachineName,
        };
        _lastStats = (JsonObject)msg.DeepClone();
        await Out(msg);
    }

    /// <summary>Stato dei pulsanti: programma aperto, muto, volume; si inviano solo le differenze.</summary>
    async Task PushState(bool all)
    {
        var items = ComputeState(all, true);
        if (items.Count > 0) await Out(new JsonObject { ["t"] = "state", ["items"] = items });
    }

    /// <summary>Stato dei pulsanti; record = aggiorna l'ultimo inviato (per inviare poi solo le differenze).</summary>
    JsonObject ComputeState(bool all, bool record)
    {
        var buttons = _config.PanelPages.Where(p => p.Type is "grid" or "claude").SelectMany(p => p.Buttons).ToList();
        var items = new JsonObject();
        List<WindowTools.Win>? wins = null;
        int vol = AudioControl.GetVolume();
        foreach (var b in buttons)
        {
            JsonObject? st = null;
            switch (b.StateSource)
            {
                case "running" when b.Action.Type == ActionType.Launch && b.Action.Path != "":
                    wins ??= WindowTools.Snapshot();
                    st = new JsonObject { ["on"] = WindowTools.IsAppOpen(b.Action.Path, wins) };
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
            if (record)
            {
                var json = st.ToJsonString();
                lock (_sentState)
                {
                    if (!all && _sentState.TryGetValue(b.Id, out var prev) && prev == json) continue;
                    _sentState[b.Id] = json;
                }
            }
            items[b.Id] = st;
        }
        return items;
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
            await Out(new JsonObject { ["t"] = "page", ["id"] = page.Id });
        }
        else if (_autoSwitched && _config.PanelPages.Any(p => p.Id == _config.DefaultPageId))
        {
            _autoSwitched = false;
            _lastAutoPage = "";
            await Out(new JsonObject { ["t"] = "page", ["id"] = _config.DefaultPageId });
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
            Log.Write(Loc.T($"Firmware {fw.Version} disponibile (pannello {info.Fw}): collega il pannello via USB o WiFi per aggiornarlo", $"Firmware {fw.Version} available (panel {info.Fw}): connect the panel over USB or WiFi to update it"));
            UserNotice?.Invoke(Loc.T("Aggiornamento del pannello", "Panel update"),
                Loc.T($"È disponibile il firmware {fw.Version} (il pannello ha {info.Fw}). Collegalo via USB o WiFi per l'aggiornamento automatico.",
                      $"Firmware {fw.Version} is available (the panel has {info.Fw}). Connect it over USB or WiFi for the automatic update."));
            return;
        }
        // la 1.1.5 si riavvia durante l'OTA (watchdog mentre cancella la flash): via USB si scrive con esptool
        if (info.Fw == "1.1.5")
        {
            await UpdateOldFirmwareAsync(info, fw);
            return;
        }
        Log.Write(Loc.T($"Aggiornamento automatico del pannello {info.Name}: {info.Fw} -> {fw.Version} via {Link.Channel}", $"Automatic update of panel {info.Name}: {info.Fw} -> {fw.Version} via {Link.Channel}"));
        UserNotice?.Invoke(Loc.T("Aggiornamento del pannello", "Panel update"),
            Loc.T($"Aggiornamento di {info.Name} da {info.Fw} a {fw.Version} in corso...", $"Updating {info.Name} from {info.Fw} to {fw.Version}..."));
        int last = -1;
        try
        {
            await Link.UpdateFirmwareAsync(fw.Data, new Progress<int>(p =>
            {
                if (p / 25 == last) return;
                last = p / 25;
                Log.Write(Loc.T($"Aggiornamento del firmware: {p}%", $"Firmware update: {p}%"));
            }));
            Log.Write(Loc.T("Firmware inviato: il pannello si riavvia", "Firmware sent: the panel is restarting"));
            UserNotice?.Invoke(Loc.T("Aggiornamento del pannello", "Panel update"),
                Loc.T($"{info.Name} aggiornato a {fw.Version}: si sta riavviando.", $"{info.Name} updated to {fw.Version}: it is restarting."));
        }
        catch (Exception ex)
        {
            Log.Write(Loc.T($"Aggiornamento automatico non riuscito: {ex.Message}", $"Automatic update failed: {ex.Message}"));
            UserNotice?.Invoke(Loc.T("Aggiornamento del pannello", "Panel update"), Loc.T($"Aggiornamento non riuscito: {ex.Message}", $"Update failed: {ex.Message}"));
        }
    }

    /// <summary>Firmware 1.1.5: aggiornamento via USB con esptool, senza cancellare impostazioni, pagine e icone.</summary>
    async Task UpdateOldFirmwareAsync(PanelInfo info, FirmwareImage fw)
    {
        var port = Link.UsbPort;
        if (port == "" || !Flasher.CanFlash(fw))
        {
            Log.Write(Loc.T($"Il firmware {info.Fw} del pannello non si aggiorna via OTA: collegalo via USB per aggiornarlo a {fw.Version}",
                            $"Panel firmware {info.Fw} cannot be updated over OTA: connect it over USB to update it to {fw.Version}"));
            UserNotice?.Invoke(Loc.T("Aggiornamento del pannello", "Panel update"),
                Loc.T($"Per aggiornare {info.Name} a {fw.Version} collegalo via USB.", $"To update {info.Name} to {fw.Version} connect it over USB."));
            return;
        }
        Log.Write(Loc.T($"Aggiornamento del pannello {info.Name} via USB ({port}): {info.Fw} -> {fw.Version}",
                        $"Updating panel {info.Name} over USB ({port}): {info.Fw} -> {fw.Version}"));
        UserNotice?.Invoke(Loc.T("Aggiornamento del pannello", "Panel update"),
            Loc.T($"Aggiornamento di {info.Name} da {info.Fw} a {fw.Version} in corso...", $"Updating {info.Name} from {info.Fw} to {fw.Version}..."));
        bool ok = false;
        try
        {
            await Link.SuspendAsync();
            ok = await Flasher.FlashKeepDataAsync(port, fw, line => { if (line.StartsWith("Wrote") || line.Contains("error", StringComparison.OrdinalIgnoreCase)) Log.Write("esptool: " + line); });
        }
        catch (Exception ex) { Log.Write("esptool: " + ex.Message); }
        finally { Link.Resume(); }
        UserNotice?.Invoke(Loc.T("Aggiornamento del pannello", "Panel update"), ok
            ? Loc.T($"{info.Name} aggiornato a {fw.Version}: si sta riavviando.", $"{info.Name} updated to {fw.Version}: it is restarting.")
            : Loc.T("Aggiornamento non riuscito (vedi il log).", "Update failed (see the log)."));
    }

    // ------------------------------------------------------------------ Claude Code

    /// <summary>Gli hook arrivano a raffica (un PreToolUse per ogni strumento): si invia al massimo ogni 300 ms.</summary>
    async Task PushClaude()
    {
        if (System.Threading.Interlocked.Exchange(ref _claudePending, 1) == 1) return;
        await Task.Delay(300);
        System.Threading.Interlocked.Exchange(ref _claudePending, 0);
        await Out(Claude.Snapshot());
    }

    void OnClaudeWaiting(string project, string message)
    {
        if (_config.ClaudeNotify)
            _ = SendNotification(new PanelNotification("claude", "Claude Code" + (project != "" ? " · " + project : ""),
                Loc.T("Aspetta una tua risposta", "Waiting for your answer"), message, DateTimeOffset.Now.ToUnixTimeSeconds()));
        var page = _config.PanelPages.FirstOrDefault(p => p.Type == "claude");
        if (_config.ClaudeAutoPage && page != null)
            _ = Out(new JsonObject { ["t"] = "page", ["id"] = page.Id });
    }
}
