using System;
using System.Threading.Tasks;
using Windows.Media.Control;
using WinDisplay.Model;

namespace WinDisplay.Services;

public sealed record MediaInfo(string Title, string Artist, string Album, string App, bool Playing, int Pos, int Dur);

/// <summary>Brano in riproduzione e comandi multimediali tramite i controlli di sistema di Windows (GSMTC):
/// funziona con Spotify, browser, lettori di Windows e qualsiasi app che li supporta.</summary>
public sealed class MediaWatcher
{
    GlobalSystemMediaTransportControlsSessionManager? _mgr;
    public MediaInfo? Current { get; private set; }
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
        catch (Exception ex) { Log.Write($"Controlli multimediali non disponibili: {ex.Message}"); }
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

    static string AppName(string aumid)
    {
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
                info = new MediaInfo(props.Title ?? "", props.Artist ?? "", props.AlbumTitle ?? "", AppName(s.SourceAppUserModelId),
                    playing, (int)Math.Max(0, pos.TotalSeconds), (int)Math.Max(0, dur.TotalSeconds));
            }
            if (info != Current)
            {
                Current = info;
                Changed?.Invoke(info);
            }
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
