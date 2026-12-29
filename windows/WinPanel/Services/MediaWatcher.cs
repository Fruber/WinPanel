using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Windows.Media.Control;
using WinPanel.Model;

namespace WinPanel.Services;

/// <summary>ArtId: identificativo della copertina attuale ("" = nessuna), cambia con l'immagine.</summary>
public sealed record MediaInfo(string Title, string Artist, string Album, string App, bool Playing, int Pos, int Dur, string ArtId = "");

/// <summary>Brano in riproduzione e comandi multimediali tramite i controlli di sistema di Windows (GSMTC):
/// funziona con Spotify, browser, lettori di Windows e qualsiasi app che li supporta.</summary>
public sealed class MediaWatcher
{
    GlobalSystemMediaTransportControlsSessionManager? _mgr;
    public MediaInfo? Current { get; private set; }

    /// <summary>Copertina del brano attuale (JPEG/PNG come la fornisce l'app) e il suo identificativo.</summary>
    public (byte[]? Data, string Id) Art { get; private set; } = (null, "");
    string _artKey = "";
    public event Action<MediaInfo?>? Changed;

    public async Task StartAsync()
    {
        try
        {
            _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _mgr.CurrentSessionChanged += (_, _) => _ = RefreshAsync();
            _mgr.SessionsChanged += (_, _) => _ = RefreshAsync();
            _ = Poll();
            await RefreshAsync();
        }
        catch (Exception ex) { Log.Write(Loc.T($"Controlli multimediali non disponibili: {ex.Message}", $"Media controls not available: {ex.Message}")); }
    }

    async Task Poll()
    {
        // le notifiche di cambio non arrivano da tutte le app: controllo anche ogni 2 s
        while (true)
        {
            await Task.Delay(2000);
            await RefreshAsync();
        }
    }

    static readonly System.Collections.Generic.Dictionary<string, string> _webApps = new();
    static bool _webAppsScanned;
    static readonly System.Collections.Generic.HashSet<string> _logged = new();

    /// <summary>Nome di un'app web installata dal browser (id "_crx_..."): dal suo collegamento nel menu Start,
    /// che la avvia con --app-id=id.</summary>
    static string WebAppName(string id, string browser)
    {
        lock (_webApps)
        {
            if (!_webAppsScanned)
            {
                _webAppsScanned = true;
                foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                             Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) })
                {
                    try
                    {
                        foreach (var lnk in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                        {
                            var args = WindowTools.ShortcutArgs(lnk);
                            var i = args.IndexOf("--app-id=", StringComparison.OrdinalIgnoreCase);
                            if (i < 0) continue;
                            var appId = args[(i + 9)..].Split(' ', '"')[0];
                            _webApps.TryAdd(appId, Path.GetFileNameWithoutExtension(lnk));
                        }
                    }
                    catch { }
                }
            }
            if (_webApps.TryGetValue(id, out var name)) return name;
            // Chrome accorcia l'id nell'AppUserModelID: primi 10 + ultimi 16 caratteri dei 32
            if (id.Length > 10 && id.Length < 32)
                foreach (var kv in _webApps)
                    if (kv.Key.Length > id.Length && kv.Key.StartsWith(id[..10]) && kv.Key.EndsWith(id[10..])) return kv.Value;
            if (_logged.Add(id)) Log.Write(Loc.T($"App web non trovata nei collegamenti del menu Start: {id}", $"Web app not found among Start menu shortcuts: {id}"));
        }
        return id is "cinhimbnkkaeohfgghhklpknlkffjgod" or "cinhimbnkkghhklpknlkffjgod" ? "YouTube Music" : Loc.T($"App di {browser}", $"{browser} app");
    }

    static string AppName(string aumid)
    {
        // app web di Chrome o Edge: "Chrome._crx_<id>", "MSEdge._crx_<id>"
        var crx = aumid.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase);
        if (crx >= 0)
            return WebAppName(aumid[(crx + 5)..], aumid.StartsWith("MSEdge", StringComparison.OrdinalIgnoreCase) ? "Edge" : "Chrome");
        var s = aumid;
        var bang = s.IndexOf('!');
        if (bang > 0) s = s[(bang + 1)..];
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        var dot = s.LastIndexOf('.');
        if (dot >= 0 && dot < s.Length - 1) s = s[(dot + 1)..];
        return s switch
        {
            "msedge" => "Edge",
            "chrome" => "Chrome",
            "firefox" => "Firefox",
            "Spotify" or "spotify" => "Spotify",
            "ZuneMusic" => "Lettore multimediale",
            _ => s,
        };
    }

    public async Task RefreshAsync()
    {
        try
        {
            var s = _mgr?.GetCurrentSession();
            MediaInfo? info = null;
            if (s != null)
            {
                var props = await s.TryGetMediaPropertiesAsync();
                var pb = s.GetPlaybackInfo();
                var tl = s.GetTimelineProperties();
                bool playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                var pos = tl.Position;
                // la posizione e' quella dell'ultimo aggiornamento: si aggiunge il tempo trascorso
                if (playing && tl.LastUpdatedTime > DateTimeOffset.MinValue)
                    pos += DateTimeOffset.Now - tl.LastUpdatedTime;
                var dur = tl.EndTime - tl.StartTime;
                await UpdateArtAsync(props);
                info = new MediaInfo(props.Title ?? "", props.Artist ?? "", props.AlbumTitle ?? "", AppName(s.SourceAppUserModelId),
                    playing, (int)Math.Max(0, pos.TotalSeconds), (int)Math.Max(0, dur.TotalSeconds), Art.Id);
            }
            if (info != Current)
            {
                Current = info;
                Changed?.Invoke(info);
            }
        }
        catch { }
    }

    /// <summary>Rilegge la copertina quando cambia il brano (alcune app la forniscono qualche istante dopo: si riprova
    /// finche' non arriva).</summary>
    async Task UpdateArtAsync(GlobalSystemMediaTransportControlsSessionMediaProperties props)
    {
        var key = $"{props.Title}|{props.Artist}|{props.AlbumTitle}";
        if (key == _artKey && Art.Data != null) return;
        if (key != _artKey) Art = (null, "");
        _artKey = key;
        if (props.Thumbnail == null) return;
        try
        {
            using var ras = await props.Thumbnail.OpenReadAsync();
            using var st = ras.AsStreamForRead();
            using var ms = new MemoryStream();
            await st.CopyToAsync(ms);
            if (ms.Length == 0) return;
            var data = ms.ToArray();
            Art = (data, Convert.ToHexString(SHA1.HashData(data), 0, 6).ToLowerInvariant());
        }
        catch { }
    }

    public async Task CommandAsync(string cmd)
    {
        var s = _mgr?.GetCurrentSession();
        bool ok = false;
        try
        {
            if (s != null)
                ok = cmd switch
                {
                    "PlayPause" => await s.TryTogglePlayPauseAsync(),
                    "Play" => await s.TryPlayAsync(),
                    "Pause" => await s.TryPauseAsync(),
                    "Next" => await s.TrySkipNextAsync(),
                    "Prev" => await s.TrySkipPreviousAsync(),
                    "Stop" => await s.TryStopAsync(),
                    _ => false,
                };
        }
        catch { }
        if (!ok)
        {
            // nessuna sessione: tasti multimediali classici
            ushort vk = cmd switch { "Next" => 0xB0, "Prev" => 0xB1, "Stop" => 0xB2, _ => 0xB3 };
            InputSim.SendVk(vk);
        }
        await Task.Delay(300);
        await RefreshAsync();
    }
}
