using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using WinPanel.Model;
using WinPanel.Services;

namespace WinPanel.Panel;

public enum LinkState { Disconnected, Searching, Connected, Syncing }

public sealed class PanelInfo
{
    public string Name = "", Id = "", Fw = "", Via = "", CfgHash = "", IconsHash = "", Theme = "";
    public string Wifi = "", Ssid = "", Ip = "", Reset = "";
    public bool Ble;
}

/// <summary>Collegamento al pannello: sceglie il canale (USB, WiFi, Bluetooth), mantiene la sessione,
/// sincronizza layout e icone e smista i messaggi ricevuti.</summary>
public sealed class PanelLink
{
    readonly Func<AppConfig> _cfg;
    LineTransport? _t;
    CancellationTokenSource? _cts;
    readonly ConcurrentDictionary<string, TaskCompletionSource<JsonObject>> _waits = new();
    TaskCompletionSource<JsonObject>? _hello;
    DateTime _lastRx;
    readonly SemaphoreSlim _syncLock = new(1, 1);

    public LinkState State { get; private set; }
    public PanelInfo? Info { get; private set; }
    public string Channel => _t == null ? "" : $"{ChannelName(_t.Kind)} ({_t.Description})";
    public bool IsConnected => State is LinkState.Connected or LinkState.Syncing;
    /// <summary>Porta COM del collegamento USB attuale ("" se non e' USB).</summary>
    public string UsbPort => _t?.Kind == "usb" ? _t.Description : "";

    public event Action? StateChanged;
    public event Action? Connected;                          // dopo hello e sincronizzazione
    public event Action<string, string, bool>? Pressed;      // id, pagina, pressione lunga
    public event Action<string, int?>? Command;              // comandi delle pagine integrate
    public event Action<string?>? NotificationDismissed;
    public event Action<JsonObject>? PanelSettings;           // impostazioni cambiate sul pannello
    public event Action<JsonObject>? NetStatus;
    public event Action<int, string>? Progress;               // percentuale (-1 = fine), testo

    public PanelLink(Func<AppConfig> cfg) => _cfg = cfg;

    public static string ChannelName(string kind) => kind switch { "usb" => "USB", "wifi" => "WiFi", "ble" => "Bluetooth", _ => kind };

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => Loop(_cts.Token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        _t?.Dispose();
    }

    /// <summary>Chiude il canale attuale: il ciclo ne cerca subito un altro (dopo un cambio di impostazioni).</summary>
    public void Reconnect() => _t?.Dispose();

    volatile bool _paused;

    /// <summary>Sospende il collegamento e libera la porta COM (per esptool); Resume() lo riprende.</summary>
    public async Task SuspendAsync()
    {
        _paused = true;
        _t?.Dispose();
        for (int i = 0; i < 50 && State != LinkState.Disconnected; i++) await Task.Delay(100);
        await Task.Delay(500);
    }

    public void Resume() => _paused = false;
    public bool Paused => _paused;

    /// <summary>Cancella impostazioni (anche WiFi), pagine e icone del pannello e lo riavvia.</summary>
    public async Task FactoryResetAsync() =>
        await RequestAsync(new JsonObject { ["t"] = "factory_reset" }, "factory_reset", 15000);

    void SetState(LinkState s)
    {
        if (State == s) return;
        State = s;
        StateChanged?.Invoke();
    }

    async Task Loop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (_paused)
                {
                    SetState(LinkState.Disconnected);
                    await Task.Delay(500, ct);
                    continue;
                }
                SetState(LinkState.Searching);
                var t = await FindPanel(ct);
                if (t == null)
                {
                    SetState(LinkState.Disconnected);
                    await Task.Delay(4000, ct);
                    continue;
                }
                _t = t;
                Log.Write(Loc.T($"Collegato al pannello {Info?.Name} via {Channel}, firmware {Info?.Fw}", $"Connected to panel {Info?.Name} via {Channel}, firmware {Info?.Fw}") +
                          (Info?.Reset is "panic" or "int_wdt" or "task_wdt" or "wdt" or "brownout" ? Loc.T($" (ultimo riavvio: {Info.Reset}!)", $" (last restart: {Info.Reset}!)") : ""));
                SetState(LinkState.Connected);
                await SyncAsync(false);
                Connected?.Invoke();

                // keepalive: ping ogni 5 s, sessione persa dopo 15 s di silenzio
                while (!ct.IsCancellationRequested && !t.IsClosed)
                {
                    await Task.Delay(5000, ct);
                    if ((DateTime.UtcNow - _lastRx).TotalSeconds > 15)
                    {
                        Log.Write(Loc.T("Pannello non risponde: riconnessione", "Panel not responding: reconnecting"));
                        break;
                    }
                    try { await SendAsync(new JsonObject { ["t"] = "ping" }); } catch { break; }
                }
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Log.Write(Loc.T($"Collegamento: {ex.Message}", $"Connection: {ex.Message}")); }
            _t?.Dispose();
            _t = null;
            Info = null;
            SetState(LinkState.Disconnected);
            if (!ct.IsCancellationRequested) await Task.Delay(1500, ct).ContinueWith(_ => { });
        }
    }

    async Task<LineTransport?> FindPanel(CancellationToken ct)
    {
        var cfg = _cfg();
        var mode = cfg.Mode;
        if (mode is ConnectionMode.Auto or ConnectionMode.Usb)
        {
            var ports = string.IsNullOrEmpty(cfg.ComPort) ? SerialTransport.CandidatePorts() : new List<string> { cfg.ComPort };
            foreach (var p in ports)
            {
                var t = await TryOpen(() => Task.FromResult<LineTransport>(SerialTransport.Open(p)), 2500);
                if (t != null) return t;
            }
        }
        if (mode is ConnectionMode.Auto or ConnectionMode.Wifi)
        {
            var hosts = new List<string>();
            if (!string.IsNullOrWhiteSpace(cfg.WifiHost)) hosts.Add(cfg.WifiHost.Trim());
            else hosts.AddRange((await TcpTransport.DiscoverAsync()).Select(d => d.Ip));
            foreach (var h in hosts)
            {
                var t = await TryOpen(async () => await TcpTransport.ConnectAsync(h), 3000);
                if (t != null) return t;
            }
        }
        if (mode is ConnectionMode.Auto or ConnectionMode.Bluetooth)
        {
            ulong addr = cfg.BleAddress;
            if (addr == 0)
            {
                var found = await BleTransport.ScanAsync(mode == ConnectionMode.Auto ? 3000 : 5000);
                addr = found.OrderByDescending(f => f.Rssi).FirstOrDefault()?.Address ?? 0;
            }
            if (addr != 0)
            {
                var t = await TryOpen(async () => await BleTransport.ConnectAsync(addr), 6000);
                if (t != null) return t;
            }
        }
        return null;
    }

    /// <summary>Apre il canale e verifica che dall'altra parte ci sia un pannello (risposta a hello).</summary>
    async Task<LineTransport?> TryOpen(Func<Task<LineTransport>> open, int timeoutMs)
    {
        LineTransport? t = null;
        try
        {
            t = await open();
            t.LineReceived += OnLine;
            t.Closed += OnClosed;
            _hello = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
            var hello = new JsonObject { ["t"] = "hello", ["app"] = "WinPanel", ["ver"] = "1.0.0", ["host"] = Environment.MachineName };
            // la USB puo' contenere residui: si ripete hello finche' il pannello risponde
            for (int i = 0; i < 3 && !_hello.Task.IsCompleted; i++)
            {
                await t.SendAsync(hello.ToJsonString());
                await Task.WhenAny(_hello.Task, Task.Delay(timeoutMs / 3));
            }
            if (!_hello.Task.IsCompleted) throw new TimeoutException("nessuna risposta");
            Info = ParseHello(_hello.Task.Result, t.Kind);
            _lastRx = DateTime.UtcNow;
            return t;
        }
        catch (Exception ex)
        {
            Log.Write(Loc.T($"Tentativo {t?.Kind} {t?.Description}: {ex.Message}", $"Attempt {t?.Kind} {t?.Description}: {ex.Message}"));
            if (t != null)
            {
                t.LineReceived -= OnLine;
                t.Closed -= OnClosed;
                t.Dispose();
            }
            return null;
        }
    }

    static PanelInfo ParseHello(JsonObject o, string via) => new()
    {
        Name = Str(o, "name"), Id = Str(o, "id"), Fw = Str(o, "fw"), Via = via,
        CfgHash = Str(o, "cfg_hash"), IconsHash = Str(o, "icons_hash"), Theme = Str(o, "theme"),
        Wifi = Str(o, "wifi"), Ssid = Str(o, "ssid"), Ip = Str(o, "ip"), Reset = Str(o, "reset"),
        Ble = o["ble"]?.GetValue<bool>() ?? false,
    };

    static string Str(JsonObject o, string k) => o[k]?.GetValue<string>() ?? "";

    void OnClosed()
    {
        foreach (var w in _waits.Values) w.TrySetException(new Exception("collegamento chiuso"));
        _waits.Clear();
    }

    void OnLine(string line)
    {
        _lastRx = DateTime.UtcNow;
        JsonObject? o;
        try { o = JsonNode.Parse(line) as JsonObject; } catch { return; }
        if (o == null) return;
        var t = Str(o, "t");
        try
        {
            switch (t)
            {
                case "hello": _hello?.TrySetResult(o); break;
                case "pong": break;
                case "ack":
                    if (_waits.TryRemove(Str(o, "op"), out var w)) w.TrySetResult(o);
                    break;
                case "press":
                    Pressed?.Invoke(Str(o, "id"), Str(o, "page"), o["long"]?.GetValue<bool>() ?? false);
                    break;
                case "cmd":
                    Command?.Invoke(Str(o, "cmd"), o["v"]?.GetValue<int>());
                    break;
                case "notify_dismiss":
                    NotificationDismissed?.Invoke(o["id"]?.GetValue<string>());
                    break;
                case "settings": PanelSettings?.Invoke(o); break;
                case "net":
                    if (Info != null)
                    {
                        Info.Wifi = Str(o, "wifi");
                        Info.Ssid = Str(o, "ssid");
                        Info.Ip = Str(o, "ip");
                    }
                    NetStatus?.Invoke(o);
                    break;
                case "log": Log.Write("[pannello] " + Str(o, "m")); break;
            }
        }
        catch (Exception ex) { Log.Write(Loc.T($"Messaggio {t}: {ex.Message}", $"Message {t}: {ex.Message}")); }
    }

    public async Task SendAsync(JsonObject msg)
    {
        var t = _t;
        if (t == null || t.IsClosed) return;
        await t.SendAsync(msg.ToJsonString());
    }

    /// <summary>Invia e aspetta la conferma (ack) dell'operazione.</summary>
    async Task<JsonObject> RequestAsync(JsonObject msg, string op, int timeoutMs = 8000)
    {
        var tcs = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        _waits[op] = tcs;
        await SendAsync(msg);
        if (await Task.WhenAny(tcs.Task, Task.Delay(timeoutMs)) != tcs.Task)
        {
            _waits.TryRemove(op, out _);
            throw new TimeoutException(Loc.T($"il pannello non ha confermato '{op}'", $"the panel did not confirm '{op}'"));
        }
        var r = await tcs.Task;
        if (!(r["ok"]?.GetValue<bool>() ?? false)) throw new Exception($"{op}: {Str(r, "err")}");
        return r;
    }

    // ------------------------------------------------------------------ sincronizzazione

    /// <summary>Invia icone e layout se diversi da quelli del pannello (force = sempre).</summary>
    public async Task SyncAsync(bool force)
    {
        if (!IsConnected || Info == null) return;
        await _syncLock.WaitAsync();
        try
        {
            SetState(LinkState.Syncing);
            var cfg = _cfg();
            var icons = await App.OnUi(() => BuildIcons(cfg));
            var iconsHash = HashIcons(icons);
            if (force || iconsHash != Info.IconsHash)
            {
                await SendIcons(icons, iconsHash);
                Info.IconsHash = iconsHash;
            }
            var layout = BuildLayout(cfg);
            var json = layout.ToJsonString();
            var hash = Util.ShortHash(json);
            if (force || hash != Info.CfgHash)
            {
                Progress?.Invoke(100, Loc.T("Invio configurazione...", "Sending configuration..."));
                await RequestAsync(new JsonObject { ["t"] = "cfg", ["hash"] = hash, ["data"] = layout }, "cfg", 30000);
                Info.CfgHash = hash;
                Log.Write(Loc.T($"Configurazione inviata ({json.Length} byte)", $"Configuration sent ({json.Length} bytes)"));
            }
        }
        catch (Exception ex)
        {
            Log.Write(Loc.T($"Sincronizzazione non riuscita: {ex.Message}", $"Sync failed: {ex.Message}"));
        }
        finally
        {
            Progress?.Invoke(-1, "");
            if (State == LinkState.Syncing) SetState(LinkState.Connected);
            _syncLock.Release();
        }
    }

    static List<PanelIcon> BuildIcons(AppConfig cfg)
    {
        var list = new List<PanelIcon>();
        var seen = new HashSet<string>();
        foreach (var b in cfg.PanelPages.Where(p => p.Type is "grid" or "claude").SelectMany(p => p.Buttons))
        {
            var key = b.Icon.Key;
            if (key == "" || !seen.Add(key)) continue;
            var ic = IconRenderer.Render(b.Icon);
            if (ic != null) list.Add(ic);
        }
        return list;
    }

    static string HashIcons(List<PanelIcon> icons)
    {
        using var sha = System.Security.Cryptography.SHA1.Create();
        foreach (var i in icons.OrderBy(i => i.Key, StringComparer.Ordinal))
        {
            var k = Encoding.UTF8.GetBytes(i.Key + i.Fmt);
            sha.TransformBlock(k, 0, k.Length, null, 0);
            sha.TransformBlock(i.Data, 0, i.Data.Length, null, 0);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!, 0, 10).ToLowerInvariant();
    }

    async Task SendIcons(List<PanelIcon> icons, string hash)
    {
        Log.Write(Loc.T($"Invio di {icons.Count} icone via {Channel}", $"Sending {icons.Count} icons via {Channel}"));
        int chunk = _t?.Kind == "ble" ? 1536 : 3072;
        await RequestAsync(new JsonObject { ["t"] = "icons_begin", ["hash"] = hash, ["count"] = icons.Count }, "icons_begin", 20000);
        int done = 0;
        foreach (var ic in icons)
        {
            Progress?.Invoke(done * 100 / Math.Max(1, icons.Count), Loc.T($"Icone {done + 1}/{icons.Count}", $"Icons {done + 1}/{icons.Count}"));
            for (int off = 0; off < ic.Data.Length; off += chunk)
            {
                int n = Math.Min(chunk, ic.Data.Length - off);
                await RequestAsync(new JsonObject
                {
                    ["t"] = "icon", ["id"] = ic.Key, ["w"] = ic.W, ["h"] = ic.H, ["fmt"] = ic.Fmt,
                    ["off"] = off, ["size"] = ic.Data.Length, ["d"] = Convert.ToBase64String(ic.Data, off, n),
                }, "icon", 20000);
            }
            done++;
        }
        await RequestAsync(new JsonObject { ["t"] = "icons_end" }, "icons_end", 30000);
    }

    /// <summary>Layout per il pannello: solo cio' che serve a disegnare (le azioni restano sul PC).</summary>
    public static JsonObject BuildLayout(AppConfig cfg)
    {
        var pages = new JsonArray();
        foreach (var p in cfg.PanelPages)
        {
            var po = new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["type"] = p.Type };
            if (p.Type is "grid" or "claude")
            {
                po["cols"] = p.Cols;
                po["rows"] = p.Rows;
                var btns = new JsonArray();
                foreach (var b in p.Buttons.OrderBy(b => b.Pos))
                {
                    var bo = new JsonObject { ["id"] = b.Id, ["pos"] = b.Pos, ["label"] = b.Label };
                    if (b.W > 1) bo["w"] = b.W;
                    if (b.H > 1) bo["h"] = b.H;
                    if (b.Icon.Key != "") bo["icon"] = b.Icon.Key;
                    if (b.Icon.Kind == IconKind.Symbol) bo["sym"] = b.Icon.Symbol;
                    if (!string.IsNullOrEmpty(b.Color)) bo["color"] = b.Color;
                    if (!string.IsNullOrEmpty(b.Local)) bo["local"] = b.Local;
                    btns.Add(bo);
                }
                po["buttons"] = btns;
            }
            pages.Add(po);
        }
        return new JsonObject
        {
            ["theme"] = cfg.Theme, ["brightness"] = cfg.Brightness, ["dim_after"] = cfg.DimAfter,
            ["dim_level"] = cfg.DimLevel, ["lang"] = Loc.Lang, ["pages"] = pages,
        };
    }

    // ------------------------------------------------------------------ comandi

    public Task SendSettingsAsync(AppConfig c) => SendAsync(new JsonObject
    {
        ["t"] = "set", ["theme"] = c.Theme, ["brightness"] = c.Brightness, ["dim_after"] = c.DimAfter, ["dim_level"] = c.DimLevel,
        ["lang"] = Loc.Lang,
    });

    public async Task SetWifiAsync(string ssid, string pass) =>
        await RequestAsync(new JsonObject { ["t"] = "wifi", ["ssid"] = ssid, ["pass"] = pass }, "wifi");

    public Task SetPanelAsync(JsonObject fields)
    {
        fields["t"] = "set";
        return SendAsync(fields);
    }

    /// <summary>Schermata del pannello in PNG: il pannello fotografa lo schermo (LVGL) e invia i pixel RGB565 a pezzi.</summary>
    public async Task<byte[]> CaptureScreenAsync()
    {
        if (!IsConnected) throw new InvalidOperationException(Loc.T("Pannello non collegato", "Panel not connected"));
        var r = await RequestAsync(new JsonObject { ["t"] = "shot" }, "shot", 10000);
        int w = r["w"]!.GetValue<int>(), h = r["h"]!.GetValue<int>(), stride = r["stride"]!.GetValue<int>(), size = r["size"]!.GetValue<int>();
        var raw = new byte[size];
        int off = 0;
        while (off < size)
        {
            var c = await RequestAsync(new JsonObject { ["t"] = "shot_get", ["off"] = off }, "shot_get", 10000);
            var d = Convert.FromBase64String(c["d"]!.GetValue<string>());
            Buffer.BlockCopy(d, 0, raw, off, Math.Min(d.Length, size - off));
            off += d.Length;
            Progress?.Invoke(off * 100 / size, Loc.T("Schermata del pannello...", "Panel screenshot..."));
        }
        Progress?.Invoke(-1, "");
        // RGB565 little-endian -> BGRA32
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int v = raw[y * stride + x * 2] | raw[y * stride + x * 2 + 1] << 8;
                int i = (y * w + x) * 4;
                int r5 = v >> 11, g6 = (v >> 5) & 63, b5 = v & 31;
                px[i] = (byte)(b5 << 3 | b5 >> 2);
                px[i + 1] = (byte)(g6 << 2 | g6 >> 4);
                px[i + 2] = (byte)(r5 << 3 | r5 >> 2);
                px[i + 3] = 255;
            }
        var bmp = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, w * 4);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var ms = new System.IO.MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    public Task RebootAsync() => SendAsync(new JsonObject { ["t"] = "reboot" });

    public async Task UpdateFirmwareAsync(byte[] bin, IProgress<int> progress)
    {
        int chunk = _t?.Kind == "ble" ? 1536 : 4096;
        await RequestAsync(new JsonObject { ["t"] = "ota_begin", ["size"] = bin.Length }, "ota_begin", 30000);
        for (int off = 0; off < bin.Length; off += chunk)
        {
            int n = Math.Min(chunk, bin.Length - off);
            await RequestAsync(new JsonObject
            {
                ["t"] = "ota", ["off"] = off, ["size"] = bin.Length, ["d"] = Convert.ToBase64String(bin, off, n),
            }, "ota", 15000);
            progress.Report((off + n) * 100 / bin.Length);
        }
        await RequestAsync(new JsonObject { ["t"] = "ota_end" }, "ota_end", 30000);
        // il pannello si riavvia, ma la porta USB puo' restare aperta: ci si ricollega per rileggere versione e stato
        _ = Task.Delay(4000).ContinueWith(_ => Reconnect());
    }
}
