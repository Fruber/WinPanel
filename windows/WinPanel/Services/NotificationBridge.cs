using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;
using WinPanel.Model;

namespace WinPanel.Services;

public sealed record PanelNotification(string Id, string App, string Title, string Body, long Ts);

/// <summary>Notifiche verso il pannello da due sorgenti:
/// 1) notifiche di Windows (UserNotificationListener; richiede il permesso "Accesso alle notifiche"),
/// 2) API locale http://localhost:47902/notify per script e programmi (POST JSON {app,title,body} o GET ?title=&amp;body=).</summary>
public sealed class NotificationBridge
{
    UserNotificationListener? _listener;
    readonly HashSet<uint> _seen = new();
    HttpListener? _http;
    /// <summary>Schermata del pannello (PNG) per /screenshot.</summary>
    public Func<Task<byte[]>>? Screenshot { get; set; }
    public event Action<PanelNotification>? Received;
    public event Action<string>? Removed;
    /// <summary>Richieste HTTP diverse da /notify: /page?id=..., /state?id=...&amp;on=true</summary>
    public event Action<string, Dictionary<string, string>>? HttpCommand;
    public string ListenerStatus { get; private set; } = Loc.T("non avviato", "not started");
    /// <summary>POST /claude dagli hook HTTP di Claude Code (corpo JSON dell'evento).</summary>
    public event Action<string>? ClaudeHook;
    /// <summary>POST /claude/statusline dalla status line: restituisce il testo da mostrare.</summary>
    public Func<string, string>? ClaudeStatusLine;

    public async Task StartAsync(int httpPort, bool readWindowsNotifications)
    {
        StartHttp(httpPort);
        if (!readWindowsNotifications)
        {
            ListenerStatus = Loc.T("disattivata", "off");
            return;
        }
        try
        {
            _listener = UserNotificationListener.Current;
            var access = await _listener.RequestAccessAsync();
            ListenerStatus = access switch
            {
                UserNotificationListenerAccessStatus.Allowed => Loc.T("attivo", "on"),
                UserNotificationListenerAccessStatus.Denied => Loc.T("negato (Impostazioni > Privacy > Notifiche)", "denied (Settings > Privacy > Notifications)"),
                _ => Loc.T("non concesso", "not granted"),
            };
            if (access != UserNotificationListenerAccessStatus.Allowed)
            {
                Log.Write(Loc.T($"Lettura notifiche di Windows: {ListenerStatus}", $"Reading Windows notifications: {ListenerStatus}"));
                _listener = null;
                return;
            }
            // segna come gia' viste quelle presenti all'avvio
            foreach (var n in await _listener.GetNotificationsAsync(NotificationKinds.Toast)) _seen.Add(n.Id);
            _ = Poll();
            Log.Write(Loc.T("Lettura notifiche di Windows attiva", "Reading Windows notifications: on"));
        }
        catch (Exception ex)
        {
            ListenerStatus = Loc.T("non disponibile", "not available");
            Log.Write(Loc.T($"Lettura notifiche di Windows non disponibile ({ex.Message}). Resta attiva l'API locale.", $"Reading Windows notifications not available ({ex.Message}). The local API stays on."));
            _listener = null;
        }
    }

    async Task Poll()
    {
        while (_listener != null)
        {
            try
            {
                var list = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
                var current = new HashSet<uint>();
                foreach (var n in list)
                {
                    current.Add(n.Id);
                    if (_seen.Contains(n.Id)) continue;
                    _seen.Add(n.Id);
                    var p = Convert(n);
                    if (p != null) Received?.Invoke(p);
                }
                foreach (var gone in _seen.Where(id => !current.Contains(id)).ToList())
                {
                    _seen.Remove(gone);
                    Removed?.Invoke("w" + gone);
                }
            }
            catch { }
            await Task.Delay(1500);
        }
    }

    static PanelNotification? Convert(UserNotification n)
    {
        try
        {
            var binding = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
            var texts = binding?.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? new();
            string app = "";
            try { app = n.AppInfo.DisplayInfo.DisplayName; } catch { }
            return new PanelNotification("w" + n.Id, app, texts.FirstOrDefault() ?? "", string.Join(" ", texts.Skip(1)),
                n.CreationTime.ToUnixTimeSeconds());
        }
        catch { return null; }
    }

    public void Dismiss(string? id)
    {
        if (_listener == null) return;
        try
        {
            if (id == null) _listener.ClearNotifications();
            else if (id.StartsWith('w') && uint.TryParse(id[1..], out var nid)) _listener.RemoveNotification(nid);
        }
        catch { }
    }

    void StartHttp(int port)
    {
        try
        {
            _http = new HttpListener();
            _http.Prefixes.Add($"http://localhost:{port}/");
            _http.Prefixes.Add($"http://127.0.0.1:{port}/");
            _http.Start();
            _ = HttpLoop();
            Log.Write(Loc.T($"API locale su http://localhost:{port}/notify", $"Local API on http://localhost:{port}/notify"));
        }
        catch (Exception ex) { Log.Write(Loc.T($"API locale non avviata: {ex.Message}", $"Local API not started: {ex.Message}")); }
    }

    async Task HttpLoop()
    {
        while (_http is { IsListening: true })
        {
            HttpListenerContext ctx;
            try { ctx = await _http.GetContextAsync(); } catch { break; }
            try
            {
                var cpath = ctx.Request.Url!.AbsolutePath.Trim('/').ToLowerInvariant();
                if (cpath == "screenshot" && Screenshot != null)
                {
                    // schermata del pannello in PNG
                    try
                    {
                        var png = await Screenshot();
                        ctx.Response.ContentType = "image/png";
                        await ctx.Response.OutputStream.WriteAsync(png);
                    }
                    catch (Exception ex)
                    {
                        ctx.Response.StatusCode = 503;
                        await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(ex.Message));
                    }
                    ctx.Response.Close();
                    continue;
                }
                if (cpath is "claude" or "claude/statusline")
                {
                    using var cr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                    var raw = await cr.ReadToEndAsync();
                    if (cpath == "claude")
                    {
                        ClaudeHook?.Invoke(raw);
                        ctx.Response.StatusCode = 204;   // corpo vuoto = nessun effetto su Claude Code
                    }
                    else
                    {
                        var text = Encoding.UTF8.GetBytes(ClaudeStatusLine?.Invoke(raw) ?? "");
                        ctx.Response.ContentType = "text/plain; charset=utf-8";
                        await ctx.Response.OutputStream.WriteAsync(text);
                    }
                    ctx.Response.Close();
                    continue;
                }
                var q = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string? k in ctx.Request.QueryString.AllKeys)
                    if (k != null) q[k] = ctx.Request.QueryString[k] ?? "";
                if (ctx.Request.HasEntityBody)
                {
                    using var r = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
                    var body = await r.ReadToEndAsync();
                    if (JsonNode.Parse(body) is JsonObject o)
                        foreach (var kv in o) q[kv.Key] = kv.Value?.ToString() ?? "";
                }
                var path = ctx.Request.Url!.AbsolutePath.Trim('/').ToLowerInvariant();
                if (path == "notify")
                {
                    var id = q.TryGetValue("id", out var i) && i != "" ? i : "h" + DateTime.Now.Ticks;
                    Received?.Invoke(new PanelNotification(id, q.GetValueOrDefault("app", "WinPanel"),
                        q.GetValueOrDefault("title", ""), q.GetValueOrDefault("body", ""), DateTimeOffset.Now.ToUnixTimeSeconds()));
                }
                else HttpCommand?.Invoke(path, q);
                ctx.Response.StatusCode = 200;
                var ok = Encoding.UTF8.GetBytes("{\"ok\":true}");
                ctx.Response.ContentType = "application/json";
                await ctx.Response.OutputStream.WriteAsync(ok);
            }
            catch
            {
                ctx.Response.StatusCode = 400;
            }
            ctx.Response.Close();
        }
    }
}
