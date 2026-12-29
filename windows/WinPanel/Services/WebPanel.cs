using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using WinPanel.Model;

namespace WinPanel.Services;

/// <summary>Pannello web: la webapp (compresa nell'eseguibile) servita nella rete locale per tablet e telefoni.
/// Riceve via WebSocket gli stessi messaggi del pannello (stato, media, statistiche, notifiche, Claude) e manda
/// indietro pressioni e comandi. Server HTTP minimo su TcpListener: non richiede permessi di amministratore.</summary>
public sealed class WebPanel
{
    sealed class Client
    {
        public int Id;
        public WebSocket Ws = null!;
        public string Remote = "";
        public readonly Channel<string> Out = Channel.CreateBounded<string>(new BoundedChannelOptions(256)
        {
            FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true,
        });
    }

    TcpListener? _listener;
    CancellationTokenSource? _cts;
    readonly ConcurrentDictionary<int, Client> _clients = new();
    int _nextId;
    string _key = "";
    readonly ConcurrentDictionary<string, (byte[] Png, bool Mask)?> _iconCache = new();
    Dictionary<string, IconRef> _icons = new();
    readonly Func<AppConfig> _cfg;

    public int Port { get; private set; }
    public bool Running => _listener != null;
    public string Error { get; private set; } = "";
    public bool HasClients => !_clients.IsEmpty;
    public int ClientCount => _clients.Count;
    public IEnumerable<string> ClientAddresses => _clients.Values.Select(c => c.Remote);

    public event Action<string, string, bool>? Pressed;      // id, pagina, pressione lunga
    public event Action<string, int?>? Command;
    public event Action<string?>? NotificationDismissed;
    /// <summary>Nuovo dispositivo collegato: l'Agent gli manda lo stato attuale (funzione per l'invio al solo client).</summary>
    public event Action<Func<JsonObject, Task>>? ClientConnected;
    public event Action? ClientsChanged;

    public WebPanel(Func<AppConfig> cfg) => _cfg = cfg;

    /// <summary>Copertina del brano in riproduzione (dati e identificativo).</summary>
    public Func<(byte[]? Data, string Id)>? ArtProvider { get; set; }

    public static string NewKey()
    {
        const string chars = "abcdefghijkmnpqrstuvwxyz23456789";
        var b = RandomNumberGenerator.GetBytes(12);
        return new string(b.Select(x => chars[x % chars.Length]).ToArray());
    }

    public void Start(int port, string key)
    {
        Stop();
        _key = key;
        Port = port;
        try
        {
            var l = new TcpListener(IPAddress.Any, port);
            l.Start();
            _listener = l;
            _cts = new CancellationTokenSource();
            Error = "";
            _ = AcceptLoop(l, _cts.Token);
            Log.Write(Loc.T($"Pannello web su http://{LocalHosts().First()}:{port}/", $"Web panel on http://{LocalHosts().First()}:{port}/"));
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Log.Write(Loc.T($"Pannello web non avviato: {ex.Message}", $"Web panel not started: {ex.Message}"));
        }
    }

    public void Stop()
    {
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { }
        _listener = null;
        foreach (var c in _clients.Values)
            try { c.Ws.Abort(); } catch { }
        _clients.Clear();
        ClientsChanged?.Invoke();
    }

    /// <summary>Indirizzi IPv4 del PC nella rete locale (prima quelli con un gateway).</summary>
    public static List<string> LocalAddresses()
    {
        var list = new List<(string Ip, bool Gw)>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var props = ni.GetIPProperties();
            bool gw = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            foreach (var ua in props.UnicastAddresses)
                if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address) &&
                    !ua.Address.ToString().StartsWith("169.254."))
                    list.Add((ua.Address.ToString(), gw));
        }
        return list.OrderByDescending(x => x.Gw).Select(x => x.Ip).Distinct().ToList();
    }

    /// <summary>Indirizzi con cui raggiungere il PC: prima il nome del PC, poi nome.dominio della rete (es. pc.fritz.box,
    /// per i dispositivi che non risolvono il solo nome), che non cambiano se il router assegna un altro IP; poi gli IP.</summary>
    public static List<string> LocalHosts()
    {
        var name = Environment.MachineName.ToLowerInvariant();
        var hosts = new List<string> { name };
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var props = ni.GetIPProperties();
            bool gw = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            var suffix = props.DnsSuffix?.Trim().TrimEnd('.').ToLowerInvariant();
            if (gw && !string.IsNullOrEmpty(suffix)) hosts.Add($"{name}.{suffix}");
        }
        hosts.AddRange(LocalAddresses());
        return hosts.Distinct().ToList();
    }

    public string UrlFor(string ip) => $"http://{ip}:{Port}/?k={_key}";

    // ------------------------------------------------------------------ messaggi

    public void Broadcast(JsonObject msg)
    {
        if (_clients.IsEmpty) return;
        var s = msg.ToJsonString();
        foreach (var c in _clients.Values) c.Out.Writer.TryWrite(s);
    }

    /// <summary>Configurazione cambiata (pagine, tema): la si rimanda a tutti.</summary>
    public void ConfigChanged()
    {
        _iconCache.Clear();
        if (_clients.IsEmpty) return;
        Broadcast(BuildLayout());
    }

    /// <summary>Layout per la webapp: come quello del pannello, con le icone come immagini e i temi.</summary>
    JsonObject BuildLayout()
    {
        var cfg = _cfg();
        var icons = new Dictionary<string, IconRef>();
        var pages = new JsonArray();
        foreach (var p in cfg.PanelPages)
        {
            var po = new JsonObject { ["id"] = p.Id, ["name"] = p.Name, ["type"] = p.Type };
            if (p.Type is "grid" or "claude")
            {
                po["cols"] = p.Cols;
                po["rows"] = p.Rows;
                // pagina di un lettore (comandi multimediali o VLC): la webapp mostra anche il brano in riproduzione
                if (p.Type == "grid" && p.Buttons.Any(b => b.Action.Type is ActionType.Media or ActionType.Vlc)) po["media"] = true;
                var btns = new JsonArray();
                foreach (var b in p.Buttons.OrderBy(b => b.Pos))
                {
                    var bo = new JsonObject { ["id"] = b.Id, ["pos"] = b.Pos, ["label"] = b.Label };
                    if (b.W > 1) bo["w"] = b.W;
                    if (b.H > 1) bo["h"] = b.H;
                    var key = b.Icon.Kind == IconKind.Symbol ? "s" + b.Icon.Symbol : b.Icon.Key;
                    if (key != "" && key != "s")
                    {
                        icons[key] = b.Icon;
                        bo["icon"] = key;
                        bo["mask"] = b.Icon.Kind != IconKind.File || !b.Icon.FullColor;
                    }
                    if (!string.IsNullOrEmpty(b.Color)) bo["color"] = b.Color;
                    if (!string.IsNullOrEmpty(b.Local)) bo["local"] = b.Local;
                    btns.Add(bo);
                }
                po["buttons"] = btns;
            }
            pages.Add(po);
        }
        _icons = icons;
        var themes = new JsonArray();
        foreach (var t in Themes.All)
        {
            var (warn, err) = Extra.TryGetValue(t.Id, out var e) ? e : (0xFBBF24u, 0xF87171u);
            themes.Add(new JsonObject
            {
                ["id"] = t.Id, ["name"] = t.Name, ["bg"] = Hex(t.Bg), ["bg2"] = Hex(t.Bg2), ["surface"] = Hex(t.Surface),
                ["surface2"] = Hex(t.Surface2), ["primary"] = Hex(t.Primary), ["accent"] = Hex(t.Accent), ["text"] = Hex(t.Text),
                ["muted"] = Hex(t.Muted), ["ok"] = Hex(t.Ok), ["warn"] = Hex(warn), ["err"] = Hex(err), ["radius"] = t.Radius,
                ["border"] = t.Border, ["light"] = t.Light, ["grad"] = t.Grad,
            });
        }
        return new JsonObject
        {
            ["t"] = "cfg", ["theme"] = cfg.Theme, ["lang"] = Loc.Lang, ["default_page"] = cfg.DefaultPageId, ["host"] = Environment.MachineName,
            ["pages"] = pages, ["themes"] = themes,
        };
    }

    static string Hex(uint c) => "#" + (c & 0xFFFFFF).ToString("x6");

    /// <summary>Colori di avviso ed errore dei temi (come in firmware/main/ui_theme.c).</summary>
    static readonly Dictionary<string, (uint, uint)> Extra = new()
    {
        ["midnight"] = (0xFBBF24, 0xF87171), ["carbon"] = (0xFACC15, 0xEF4444), ["ocean"] = (0xFCD34D, 0xFB7185),
        ["sunset"] = (0xFFD166, 0xFF5D73), ["forest"] = (0xFDE047, 0xF87171), ["rose"] = (0xFCD34D, 0xFB7185),
        ["nord"] = (0xEBCB8B, 0xBF616A), ["paper"] = (0xD97706, 0xDC2626), ["mono"] = (0xFFFFFF, 0xFFFFFF),
        ["aurora"] = (0xFACC15, 0xF87171), ["ember"] = (0xFBBF24, 0xF87171), ["neon"] = (0xFFE600, 0xFF3B6B),
        ["amethyst"] = (0xFCD34D, 0xFB7185), ["slate"] = (0xFBBF24, 0xF87171), ["matrix"] = (0xE6FF3C, 0xFF5555),
        ["arctic"] = (0xD97706, 0xDC2626), ["sand"] = (0xC2410C, 0xB91C1C),
    };

    // ------------------------------------------------------------------ HTTP

    async Task AcceptLoop(TcpListener l, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient tc;
            try { tc = await l.AcceptTcpClientAsync(ct); }
            catch { break; }
            _ = Task.Run(() => HandleAsync(tc, ct));
        }
    }

    bool KeyOk(Dictionary<string, string> q) =>
        _key != "" && q.TryGetValue("k", out var k) &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(k), Encoding.UTF8.GetBytes(_key));

    async Task HandleAsync(TcpClient tc, CancellationToken ct)
    {
        tc.NoDelay = true;
        var remote = (tc.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "";
        var stream = tc.GetStream();
        bool keep = false;
        try
        {
            // intestazioni della richiesta (al massimo 16 KB, entro 10 s)
            using var rcts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            rcts.CancelAfter(10000);
            var buf = new byte[16384];
            int len = 0, end = -1;
            while (end < 0)
            {
                if (len == buf.Length) return;
                int n = await stream.ReadAsync(buf.AsMemory(len), rcts.Token);
                if (n <= 0) return;
                len += n;
                end = IndexOf(buf, len, "\r\n\r\n"u8);
            }
            var head = Encoding.ASCII.GetString(buf, 0, end).Split("\r\n");
            var parts = head[0].Split(' ');
            if (parts.Length < 2) return;
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in head.Skip(1))
            {
                int c = h.IndexOf(':');
                if (c > 0) headers[h[..c].Trim()] = h[(c + 1)..].Trim();
            }
            var target = parts[1];
            int qi = target.IndexOf('?');
            var path = Uri.UnescapeDataString(qi >= 0 ? target[..qi] : target);
            var q = new Dictionary<string, string>();
            if (qi >= 0)
                foreach (var kv in target[(qi + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    int e = kv.IndexOf('=');
                    q[Uri.UnescapeDataString(e >= 0 ? kv[..e] : kv)] = e >= 0 ? Uri.UnescapeDataString(kv[(e + 1)..].Replace('+', ' ')) : "";
                }

            if (path == "/ws")
            {
                if (!KeyOk(q) || !headers.TryGetValue("Sec-WebSocket-Key", out var wsKey))
                {
                    await Respond(stream, 403, "text/plain", "codice non valido"u8.ToArray());
                    return;
                }
                var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(wsKey + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                var resp = "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n" +
                           $"Sec-WebSocket-Accept: {accept}\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(resp), ct);
                keep = true;
                var ws = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions
                {
                    IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(15),
                });
                await RunClient(ws, remote, tc, ct);
                return;
            }
            if (path == "/api/check")
            {
                await Respond(stream, KeyOk(q) ? 200 : 403, "application/json", Encoding.UTF8.GetBytes(KeyOk(q) ? "{\"ok\":true}" : "{\"ok\":false}"));
                return;
            }
            if (path.StartsWith("/icon/"))
            {
                if (!KeyOk(q)) { await Respond(stream, 403, "text/plain", Array.Empty<byte>()); return; }
                var key = path[6..];
                if (key.EndsWith(".png")) key = key[..^4];
                var png = await GetIcon(key, q.TryGetValue("s", out var ss) && int.TryParse(ss, out var si) ? Math.Clamp(si, 32, 256) : 128);
                if (png == null) await Respond(stream, 404, "text/plain", Array.Empty<byte>());
                else await Respond(stream, 200, "image/png", png, "Cache-Control: private, max-age=86400");
                return;
            }
            if (path == "/art")
            {
                if (!KeyOk(q)) { await Respond(stream, 403, "text/plain", Array.Empty<byte>()); return; }
                var art = ArtProvider?.Invoke() ?? (null, "");
                if (art.Data == null) { await Respond(stream, 404, "text/plain", Array.Empty<byte>()); return; }
                var ctype = art.Data.Length > 3 && art.Data[0] == 0x89 && art.Data[1] == 0x50 ? "image/png" : "image/jpeg";
                await Respond(stream, 200, ctype, art.Data, "Cache-Control: private, max-age=86400");
                return;
            }
            if (path is "/app-192.png" or "/app-512.png")
            {
                var t = Themes.Get(_cfg().Theme);
                int size = path.Contains("512") ? 512 : 192;
                var png = await App.OnUi(() => IconRenderer.AppIconPng(size, t.Bg));
                await Respond(stream, 200, "image/png", png, "Cache-Control: max-age=3600");
                return;
            }
            if (path == "/manifest.webmanifest")
            {
                var t = Themes.Get(_cfg().Theme);
                var m = new JsonObject
                {
                    ["id"] = "/", ["name"] = "WinPanel", ["short_name"] = "WinPanel", ["start_url"] = "/", ["scope"] = "/",
                    ["description"] = Loc.T("Pannello di comandi per il PC", "Control panel for the PC"),
                    // standalone: il tutto schermo lo gestisce la pagina (icona nella barra), cosi' se ne puo' anche uscire
                    ["display"] = "standalone",
                    ["orientation"] = "any", ["background_color"] = Hex(t.Bg), ["theme_color"] = Hex(t.Bg),
                    ["icons"] = new JsonArray(
                        new JsonObject { ["src"] = "/app-192.png", ["sizes"] = "192x192", ["type"] = "image/png" },
                        new JsonObject { ["src"] = "/app-512.png", ["sizes"] = "512x512", ["type"] = "image/png", ["purpose"] = "any maskable" }),
                };
                await Respond(stream, 200, "application/manifest+json", Encoding.UTF8.GetBytes(m.ToJsonString()));
                return;
            }
            var file = path == "/" ? "index.html" : path.TrimStart('/');
            var data = Asset(file);
            if (data == null) { await Respond(stream, 404, "text/plain", "non trovato"u8.ToArray()); return; }
            var type = Path.GetExtension(file) switch
            {
                ".html" => "text/html; charset=utf-8", ".js" => "text/javascript; charset=utf-8",
                ".css" => "text/css; charset=utf-8", ".svg" => "image/svg+xml", _ => "application/octet-stream",
            };
            await Respond(stream, 200, type, data, file == "sw.js" ? "Cache-Control: no-cache\r\nService-Worker-Allowed: /" : "Cache-Control: no-cache");
        }
        catch { }
        finally
        {
            if (!keep) tc.Dispose();
        }
    }

    static int IndexOf(byte[] b, int len, ReadOnlySpan<byte> pat) => b.AsSpan(0, len).IndexOf(pat);

    static async Task Respond(Stream s, int code, string type, byte[] body, string? extra = null)
    {
        var reason = code switch { 200 => "OK", 403 => "Forbidden", 404 => "Not Found", _ => "Error" };
        var h = $"HTTP/1.1 {code} {reason}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n" +
                (extra != null ? extra + "\r\n" : "") + "\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(h));
        await s.WriteAsync(body);
        await s.FlushAsync();
    }

    static readonly ConcurrentDictionary<string, byte[]?> _assets = new();

    /// <summary>File della webapp compresi nell'eseguibile (cartella Web).</summary>
    static byte[]? Asset(string name)
    {
        if (name.Contains("..") || name.Contains('/') || name.Contains('\\')) return null;
        return _assets.GetOrAdd(name, n =>
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("WinPanel.Web." + n);
            if (s == null) return null;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        });
    }

    async Task<byte[]?> GetIcon(string key, int size)
    {
        var ck = key + "@" + size;
        if (_iconCache.TryGetValue(ck, out var hit)) return hit?.Png;
        if (_icons.Count == 0) BuildLayout();
        if (!_icons.TryGetValue(key, out var icon)) return null;
        var png = await App.OnUi(() => IconRenderer.RenderPng(icon, size, out var mask) is { } p ? (p, mask) : ((byte[], bool)?)null);
        _iconCache[ck] = png;
        return png?.Item1;
    }

    // ------------------------------------------------------------------ WebSocket

    async Task RunClient(WebSocket ws, string remote, TcpClient tc, CancellationToken ct)
    {
        var c = new Client { Id = Interlocked.Increment(ref _nextId), Ws = ws, Remote = remote };
        _clients[c.Id] = c;
        Log.Write(Loc.T($"Pannello web: collegato {remote} ({_clients.Count} dispositivi)", $"Web panel: {remote} connected ({_clients.Count} devices)"));
        ClientsChanged?.Invoke();
        var sender = SendLoop(c, ct);
        try
        {
            c.Out.Writer.TryWrite(BuildLayout().ToJsonString());
            ClientConnected?.Invoke(m => { c.Out.Writer.TryWrite(m.ToJsonString()); return Task.CompletedTask; });
            var buf = new byte[8192];
            var msg = new MemoryStream();
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var r = await ws.ReceiveAsync(buf, ct);
                if (r.MessageType == WebSocketMessageType.Close) break;
                msg.Write(buf, 0, r.Count);
                if (msg.Length > 65536) break;
                if (!r.EndOfMessage) continue;
                var text = Encoding.UTF8.GetString(msg.GetBuffer(), 0, (int)msg.Length);
                msg.SetLength(0);
                Dispatch(text);
            }
        }
        catch { }
        finally
        {
            _clients.TryRemove(c.Id, out _);
            c.Out.Writer.TryComplete();
            try { ws.Abort(); } catch { }
            tc.Dispose();
            Log.Write(Loc.T($"Pannello web: scollegato {remote}", $"Web panel: {remote} disconnected"));
            ClientsChanged?.Invoke();
        }
        await sender;
    }

    static async Task SendLoop(Client c, CancellationToken ct)
    {
        try
        {
            await foreach (var s in c.Out.Reader.ReadAllAsync(ct))
                await c.Ws.SendAsync(Encoding.UTF8.GetBytes(s), WebSocketMessageType.Text, true, ct);
        }
        catch { }
    }

    void Dispatch(string text)
    {
        JsonObject? o;
        try { o = JsonNode.Parse(text) as JsonObject; } catch { return; }
        if (o == null) return;
        string S(string k) => o[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
        try
        {
            switch (S("t"))
            {
                case "press":
                    Pressed?.Invoke(S("id"), S("page"), o["long"]?.GetValue<bool>() ?? false);
                    break;
                case "cmd":
                    Command?.Invoke(S("cmd"), o["v"] is JsonValue jv && jv.TryGetValue<int>(out var iv) ? iv : null);
                    break;
                case "notify_dismiss":
                    NotificationDismissed?.Invoke(o["id"] is JsonValue idv && idv.TryGetValue<string>(out var id) ? id : null);
                    break;
            }
        }
        catch (Exception ex) { Log.Write(Loc.T($"Pannello web: {ex.Message}", $"Web panel: {ex.Message}")); }
    }
}
