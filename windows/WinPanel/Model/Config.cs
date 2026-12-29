using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinPanel.Model;

public enum ConnectionMode { Auto, Usb, Wifi, Bluetooth }

public enum ActionType
{
    None,
    Hotkey,        // combinazione di tasti, es. "Ctrl+Shift+Esc"
    Text,          // digita un testo
    Launch,        // avvia un programma (o lo porta in primo piano se gia' aperto)
    Url,           // apre un indirizzo web o un URI (ms-settings:, mailto:...)
    Folder,        // apre una cartella
    Command,       // comando di PowerShell (nascosto)
    Media,         // PlayPause, Next, Prev, Stop
    Volume,        // Up, Down, Mute, Set (Value)
    Mic,           // Mute (alterna)
    System,        // Lock, Sleep, Shutdown, Restart, Logoff, ShowDesktop, Screenshot, TaskManager, ...
    Clipboard,     // Copy, Cut, Paste, Undo, Redo, SelectAll, Save, Find, ...
    Window,        // Close, Minimize, Maximize, Switch, Snap...
    Browser,       // Back, Forward, Reload, NewTab, Zoom... (tasti adattati al browser in primo piano)
    VsCode,        // comandi di Visual Studio Code (scorciatoie o riga di comando Ctrl+Shift+P)
    VisualStudio,  // comandi di Visual Studio (scorciatoie o Finestra di comando Ctrl+Alt+A)
    NotepadPP,     // comandi di Notepad++ (scorciatoie predefinite)
    Word,          // comandi di Word (comandi interni di Office, indipendenti dalla lingua)
    Excel,         // comandi di Excel (idem)
    Eclipse,       // comandi di Eclipse e IDE derivati (scorciatoie o Accesso rapido Ctrl+3)
    Outlook,       // comandi di Outlook (nuovo e classico, scorciatoie standard)
    Explorer,      // comandi di Esplora file
    Terminal,      // comandi di Terminale Windows (e console di PowerShell / cmd)
    Vlc,           // comandi di VLC
    Teams,         // comandi di Microsoft Teams (porta in primo piano la finestra della riunione)
    Meet,          // comandi di Google Meet nel browser (porta in primo piano la scheda della riunione)
    PowerPoint,    // comandi di PowerPoint (comandi interni di Office e controllo della presentazione)
    Macro,         // sequenza di passi scritta in Text (una riga per passo, vedi ActionRunner.RunMacro)
}

public sealed class ActionDef
{
    public ActionType Type { get; set; }
    /// <summary>Tasti (Hotkey), nome del sotto-comando (Media, Volume, System, Clipboard, Window).</summary>
    public string Keys { get; set; } = "";
    public string Text { get; set; } = "";
    public string Path { get; set; } = "";
    public string Args { get; set; } = "";
    public string WorkDir { get; set; } = "";
    public bool RunAsAdmin { get; set; }
    /// <summary>Launch: se il programma e' gia' aperto lo porta in primo piano invece di avviarne un altro.</summary>
    public bool FocusIfRunning { get; set; } = true;
    public int Value { get; set; }
    public ActionDef Clone() => (ActionDef)MemberwiseClone();

    [JsonIgnore]
    public string Summary => Type switch
    {
        ActionType.None => Loc.T("Nessuna azione", "No action"),
        ActionType.Hotkey => Loc.T("Tasti: ", "Keys: ") + Keys,
        ActionType.Text => Loc.T("Testo: ", "Text: ") + Text,
        ActionType.Launch => Loc.T("Avvia: ", "Launch: ") + System.IO.Path.GetFileName(Path),
        ActionType.Url => Loc.T("Apri: ", "Open: ") + Path,
        ActionType.Folder => Loc.T("Cartella: ", "Folder: ") + Path,
        ActionType.Command => Loc.T("Comando: ", "Command: ") + Path,
        ActionType.Macro => $"Macro ({Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length} {Loc.T("passi", "steps")})",
        _ => $"{Type}: {Keys}",
    };
}

public enum IconKind { None, Glyph, File, Symbol }

public sealed class IconRef
{
    public IconKind Kind { get; set; }
    /// <summary>Glyph: carattere di Segoe Fluent Icons / MDL2 Assets in esadecimale, es. "E8C8".</summary>
    public string Glyph { get; set; } = "";
    /// <summary>File: percorso di un eseguibile, collegamento, cartella o immagine.</summary>
    public string Path { get; set; } = "";
    /// <summary>Symbol: simbolo integrato nel pannello (nomi LVGL: "copy", "paste", "play"...).</summary>
    public string Symbol { get; set; } = "";
    /// <summary>File: mantiene i colori originali (altrimenti l'icona e' colorata dal tema).</summary>
    public bool FullColor { get; set; } = true;

    public IconRef Clone() => (IconRef)MemberwiseClone();

    /// <summary>Chiave univoca: stessa chiave = stessa immagine sul pannello.</summary>
    [JsonIgnore]
    public string Key => Kind switch
    {
        IconKind.Glyph => "g" + Glyph.ToLowerInvariant(),
        IconKind.File => "f" + Util.ShortHash(Path.ToLowerInvariant() + (FullColor ? "1" : "0")),
        _ => "",
    };
}

public sealed class ButtonDef
{
    public string Id { get; set; } = Util.NewId("b");
    public int Pos { get; set; }
    public int W { get; set; } = 1;
    public int H { get; set; } = 1;
    public string Label { get; set; } = "";
    public IconRef Icon { get; set; } = new();
    /// <summary>"#RRGGBB" o vuoto (colore del tema).</summary>
    public string Color { get; set; } = "";
    /// <summary>Azione eseguita dal pannello (page:id, page_next, brightness_up...). Se presente, Action e' ignorata.</summary>
    public string Local { get; set; } = "";
    public ActionDef Action { get; set; } = new();
    public ActionDef LongAction { get; set; } = new();
    /// <summary>Stato mostrato sul pulsante: "" (nessuno), "running" (programma aperto), "mute", "micmute".</summary>
    public string StateSource { get; set; } = "";

    public ButtonDef Clone()
    {
        var c = (ButtonDef)MemberwiseClone();
        c.Icon = Icon.Clone();
        c.Action = Action.Clone();
        c.LongAction = LongAction.Clone();
        return c;
    }
}

public sealed class PageDef
{
    public string Id { get; set; } = Util.NewId("p");
    public string Name { get; set; } = "Pagina";
    /// <summary>grid, media, stats, notifications, clock, claude (stato + una riga di pulsanti)</summary>
    public string Type { get; set; } = "grid";
    public int Cols { get; set; } = 4;
    public int Rows { get; set; } = 3;
    public List<ButtonDef> Buttons { get; set; } = new();
    /// <summary>Scheda disabilitata: resta nella configurazione ma non viene inviata al pannello.</summary>
    public bool Disabled { get; set; }

    /// <summary>Nomi di processo (senza .exe): quando uno di questi e' in primo piano il pannello mostra la pagina.</summary>
    public List<string> AutoApps { get; set; } = new();

    [JsonIgnore]
    public string TypeLabel => (Disabled ? Loc.T("Disabilitata · ", "Disabled · ") : "") + Type switch
    {
        "grid" => $"{Loc.T("Pulsanti", "Buttons")} {Cols}×{Rows}",
        "media" => "Media",
        "stats" => Loc.T("Stato PC", "PC Status"),
        "notifications" => Loc.T("Notifiche", "Notifications"),
        "clock" => Loc.T("Orologio", "Clock"),
        "claude" => $"Claude Code, {Buttons.Count} {Loc.T("pulsanti", "buttons")}",
        _ => Type,
    };
}

public sealed class AppConfig
{
    /// <summary>Lingua dell'interfaccia, del pannello e del pannello web: "" automatica (italiano se Windows e' in
    /// italiano, altrimenti inglese), "it", "en".</summary>
    public string Language { get; set; } = "";
    public string Theme { get; set; } = "midnight";
    public int Brightness { get; set; } = 80;
    public int DimAfter { get; set; } = 120;
    public int DimLevel { get; set; } = 10;
    public ConnectionMode Mode { get; set; } = ConnectionMode.Auto;
    public string ComPort { get; set; } = "";          // vuoto = automatico
    public string WifiHost { get; set; } = "";         // vuoto = scoperta automatica
    public ulong BleAddress { get; set; }              // 0 = il primo trovato
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; } = true;
    public bool ForwardNotifications { get; set; } = true;
    public bool AutoPageSwitch { get; set; } = true;
    /// <summary>Al collegamento aggiorna il pannello se il suo firmware e' piu' vecchio di quello compreso nell'app.</summary>
    public bool AutoUpdateFirmware { get; set; } = true;
    public string DefaultPageId { get; set; } = "";
    public int HttpPort { get; set; } = 47902;
    /// <summary>Pannello web nella rete locale (tablet, telefoni): http://ip-del-pc:WebPort/?k=WebKey</summary>
    public bool WebEnabled { get; set; }
    public int WebPort { get; set; } = 47903;
    /// <summary>Codice di accesso del pannello web (nell'indirizzo e nel QR).</summary>
    public string WebKey { get; set; } = "";
    /// <summary>Quando Claude Code aspetta una risposta: notifica sul pannello.</summary>
    public bool ClaudeNotify { get; set; } = true;
    /// <summary>Quando Claude Code aspetta una risposta: mostra la pagina Claude Code.</summary>
    public bool ClaudeAutoPage { get; set; } = true;
    /// <summary>La pagina Claude Code e' gia' stata aggiunta (una volta) alle configurazioni esistenti.</summary>
    public bool ClaudePageAdded { get; set; }
    /// <summary>La pagina Browser e' gia' stata aggiunta (una volta) alle configurazioni esistenti.</summary>
    public bool BrowserPageAdded { get; set; }
    public bool VsCodePageAdded { get; set; }
    public bool VisualStudioPageAdded { get; set; }
    public bool NotepadPPPageAdded { get; set; }
    public bool OfficePagesAdded { get; set; }
    public bool EclipsePageAdded { get; set; }
    public bool OutlookPageAdded { get; set; }
    public bool ToolPagesAdded { get; set; }
    public bool MeetingPagesAdded { get; set; }
    public List<PageDef> Pages { get; set; } = new();

    static readonly JsonSerializerOptions Opts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Il progetto si chiamava WinDisplay: al primo avvio si copiano configurazione e log dalla vecchia cartella.</summary>
    static AppConfig()
    {
        try
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var old = System.IO.Path.Combine(appData, "WinDisplay");
            var now = System.IO.Path.Combine(appData, "WinPanel");
            if (Directory.Exists(old) && !Directory.Exists(now))
            {
                Directory.CreateDirectory(now);
                foreach (var f in Directory.GetFiles(old))
                    File.Copy(f, System.IO.Path.Combine(now, System.IO.Path.GetFileName(f)));
            }
        }
        catch { }
    }

    public static string Folder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinPanel");
    public static string FilePath => System.IO.Path.Combine(Folder, "config.json");

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var c = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), Opts);
                if (c != null) Loc.Init(c.Language);   // prima delle pagine aggiunte dalle migrazioni, che sono tradotte
                if (c != null && c.Pages.Count > 0)
                {
                    foreach (var p in c.Pages.Where(p => p.Type == "media" && p.Name == "In riproduzione")) p.Name = "Multimedia";
                    foreach (var p in c.Pages.Where(p => p.Type == "claude" && p.Name == "Claude Code")) p.Name = "Claude";
                    if (!c.MeetingPagesAdded)
                    {
                        c.MeetingPagesAdded = true;
                        int i = c.Pages.FindIndex(p => p.Id == "outlook");
                        if (i < 0) i = c.Pages.FindIndex(p => p.Id == "apps");
                        i = i < 0 ? Math.Min(1, c.Pages.Count) : i + 1;
                        if (!c.Pages.Any(p => p.Id == "powerpoint")) c.Pages.Insert(i++, Defaults.PowerPointPage());
                        if (!c.Pages.Any(p => p.Id == "teams")) c.Pages.Insert(i++, Defaults.TeamsPage());
                        if (!c.Pages.Any(p => p.Id == "meet")) c.Pages.Insert(i, Defaults.MeetPage());
                    }
                    if (!c.ToolPagesAdded)
                    {
                        c.ToolPagesAdded = true;
                        int i = c.Pages.FindIndex(p => p.Id == "apps");
                        i = i < 0 ? Math.Min(1, c.Pages.Count) : i + 1;
                        if (!c.Pages.Any(p => p.Id == "explorer")) c.Pages.Insert(i++, Defaults.ExplorerPage());
                        if (!c.Pages.Any(p => p.Id == "terminal")) c.Pages.Insert(i, Defaults.TerminalPage());
                        int m = c.Pages.FindIndex(p => p.Type == "media");
                        m = m < 0 ? c.Pages.Count : m + 1;
                        if (!c.Pages.Any(p => p.Id == "ytmusic")) c.Pages.Insert(m++, Defaults.YouTubeMusicPage());
                        if (!c.Pages.Any(p => p.Id == "vlc")) c.Pages.Insert(m, Defaults.VlcPage());
                    }
                    if (!c.OutlookPageAdded)
                    {
                        c.OutlookPageAdded = true;
                        if (!c.Pages.Any(p => p.Id == "outlook"))
                        {
                            int i = c.Pages.FindIndex(p => p.Id == "excel");
                            if (i < 0) i = c.Pages.FindIndex(p => p.Id == "apps");
                            c.Pages.Insert(i < 0 ? Math.Min(1, c.Pages.Count) : i + 1, Defaults.OutlookPage());
                        }
                    }
                    if (!c.EclipsePageAdded)
                    {
                        c.EclipsePageAdded = true;
                        if (!c.Pages.Any(p => p.Id == "eclipse"))
                        {
                            int i = c.Pages.FindIndex(p => p.Id == "vs");
                            if (i < 0) i = c.Pages.FindIndex(p => p.Id == "apps");
                            c.Pages.Insert(i < 0 ? Math.Min(1, c.Pages.Count) : i + 1, Defaults.EclipsePage());
                        }
                    }
                    if (!c.OfficePagesAdded)
                    {
                        c.OfficePagesAdded = true;
                        int i = c.Pages.FindIndex(p => p.Id == "npp");
                        if (i < 0) i = c.Pages.FindIndex(p => p.Id == "apps");
                        i = i < 0 ? Math.Min(1, c.Pages.Count) : i + 1;
                        if (!c.Pages.Any(p => p.Id == "word")) c.Pages.Insert(i++, Defaults.WordPage());
                        if (!c.Pages.Any(p => p.Id == "excel")) c.Pages.Insert(i, Defaults.ExcelPage());
                    }
                    if (!c.NotepadPPPageAdded)
                    {
                        c.NotepadPPPageAdded = true;
                        if (!c.Pages.Any(p => p.Id == "npp"))
                        {
                            int i = c.Pages.FindIndex(p => p.Id == "vs");
                            if (i < 0) i = c.Pages.FindIndex(p => p.Id == "apps");
                            c.Pages.Insert(i < 0 ? Math.Min(1, c.Pages.Count) : i + 1, Defaults.NotepadPPPage());
                        }
                    }
                    if (!c.VisualStudioPageAdded)
                    {
                        c.VisualStudioPageAdded = true;
                        if (!c.Pages.Any(p => p.Id == "vs"))
                        {
                            int i = c.Pages.FindIndex(p => p.Id == "vscode");
                            if (i < 0) i = c.Pages.FindIndex(p => p.Id == "apps");
                            c.Pages.Insert(i < 0 ? Math.Min(1, c.Pages.Count) : i + 1, Defaults.VisualStudioPage());
                        }
                    }
                    if (!c.VsCodePageAdded)
                    {
                        c.VsCodePageAdded = true;
                        if (!c.Pages.Any(p => p.Id == "vscode"))
                        {
                            int i = c.Pages.FindIndex(p => p.Id == "browser");
                            if (i < 0) i = c.Pages.FindIndex(p => p.Id == "apps");
                            c.Pages.Insert(i < 0 ? Math.Min(1, c.Pages.Count) : i + 1, Defaults.VsCodePage());
                        }
                    }
                    if (!c.BrowserPageAdded)
                    {
                        c.BrowserPageAdded = true;
                        if (!c.Pages.Any(p => p.Id == "browser"))
                        {
                            int i = c.Pages.FindIndex(p => p.Id == "apps");
                            c.Pages.Insert(i < 0 ? Math.Min(1, c.Pages.Count) : i + 1, Defaults.BrowserPage());
                        }
                    }
                    if (!c.ClaudePageAdded)
                    {
                        c.ClaudePageAdded = true;
                        if (!c.Pages.Any(p => p.Type == "claude"))
                        {
                            int i = c.Pages.FindIndex(p => p.Type == "media");
                            c.Pages.Insert(i < 0 ? c.Pages.Count : i + 1, Defaults.ClaudePage());
                        }
                    }
                    return c;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write($"Configurazione non leggibile: {ex.Message}");
            try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
        }
        return Defaults.Create();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Opts));
        File.Move(tmp, FilePath, true);
    }

    public string Export() => JsonSerializer.Serialize(this, Opts);

    public static AppConfig? Import(string json) => JsonSerializer.Deserialize<AppConfig>(json, Opts);

    public ButtonDef? FindButton(string id) =>
        Pages.SelectMany(p => p.Buttons).FirstOrDefault(b => b.Id == id);

    /// <summary>Schede inviate al pannello (quelle non disabilitate).</summary>
    [JsonIgnore]
    public IEnumerable<PageDef> PanelPages => Pages.Where(p => !p.Disabled);
}

public static class Util
{
    static readonly Random Rnd = new();
    public static string NewId(string prefix) => prefix + Rnd.Next(0x100000, 0xFFFFFF).ToString("x");

    public static string ShortHash(string s)
    {
        var h = System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(s));
        return Convert.ToHexString(h, 0, 8).ToLowerInvariant();
    }
}
