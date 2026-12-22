using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using WinPanel.Model;

namespace WinPanel.Services;

/// <summary>Esegue le azioni configurate per i pulsanti.</summary>
public sealed class ActionRunner
{
    readonly MediaWatcher _media;
    public event Action? AudioChanged;

    public ActionRunner(MediaWatcher media) => _media = media;

    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("powrprof.dll")] static extern bool SetSuspendState(bool hibernate, bool force, bool disableWake);
    [DllImport("user32.dll")] static extern bool ExitWindowsEx(uint flags, uint reason);

    /// <summary>Sotto-comandi disponibili per tipo (per l'editor).</summary>
    public static readonly (ActionType Type, string Key, string Label)[] SubCommands =
    {
        (ActionType.Media, "PlayPause", "Play / Pausa"), (ActionType.Media, "Next", "Brano successivo"),
        (ActionType.Media, "Prev", "Brano precedente"), (ActionType.Media, "Stop", "Stop"),
        (ActionType.Volume, "Up", "Volume +"), (ActionType.Volume, "Down", "Volume -"),
        (ActionType.Volume, "Mute", "Muto (alterna)"), (ActionType.Volume, "Set", "Imposta volume (Valore)"),
        (ActionType.Mic, "Mute", "Microfono muto (alterna)"),
        (ActionType.System, "Lock", "Blocca il PC"), (ActionType.System, "Sleep", "Sospensione"),
        (ActionType.System, "Shutdown", "Spegni"), (ActionType.System, "Restart", "Riavvia"),
        (ActionType.System, "Logoff", "Disconnetti utente"), (ActionType.System, "ShowDesktop", "Mostra desktop"),
        (ActionType.System, "Screenshot", "Cattura schermo"), (ActionType.System, "TaskManager", "Gestione attività"),
        (ActionType.System, "Explorer", "Esplora file"), (ActionType.System, "Run", "Esegui..."),
        (ActionType.System, "Settings", "Impostazioni di Windows"), (ActionType.System, "Notifications", "Centro notifiche"),
        (ActionType.System, "EmojiPanel", "Emoji"), (ActionType.System, "ClipboardHistory", "Cronologia appunti"),
        (ActionType.System, "NewDesktop", "Nuovo desktop virtuale"), (ActionType.System, "NextDesktop", "Desktop successivo"),
        (ActionType.System, "PrevDesktop", "Desktop precedente"), (ActionType.System, "MonitorOff", "Spegni monitor"),
        (ActionType.Clipboard, "Copy", "Copia"), (ActionType.Clipboard, "Cut", "Taglia"), (ActionType.Clipboard, "Paste", "Incolla"),
        (ActionType.Clipboard, "PastePlain", "Incolla senza formato"), (ActionType.Clipboard, "Undo", "Annulla"),
        (ActionType.Clipboard, "Redo", "Ripeti"), (ActionType.Clipboard, "SelectAll", "Seleziona tutto"),
        (ActionType.Clipboard, "Save", "Salva"), (ActionType.Clipboard, "Find", "Trova"), (ActionType.Clipboard, "Print", "Stampa"),
        (ActionType.Clipboard, "New", "Nuovo"), (ActionType.Clipboard, "Open", "Apri"),
        (ActionType.Window, "Close", "Chiudi finestra"), (ActionType.Window, "Minimize", "Riduci a icona"),
        (ActionType.Window, "Maximize", "Ingrandisci"), (ActionType.Window, "Restore", "Ripristina"),
        (ActionType.Window, "SnapLeft", "Affianca a sinistra"), (ActionType.Window, "SnapRight", "Affianca a destra"),
        (ActionType.Window, "Switch", "Cambia finestra (Alt+Tab)"), (ActionType.Window, "TaskView", "Visualizzazione attività"),
        (ActionType.Window, "NewTab", "Nuova scheda"), (ActionType.Window, "CloseTab", "Chiudi scheda"),
        (ActionType.Window, "ReopenTab", "Riapri scheda chiusa"), (ActionType.Window, "NextTab", "Scheda successiva"),
        (ActionType.Window, "PrevTab", "Scheda precedente"), (ActionType.Window, "Refresh", "Aggiorna"),
        (ActionType.Window, "FullScreen", "Schermo intero (F11)"), (ActionType.Window, "ZoomIn", "Zoom +"),
        (ActionType.Window, "ZoomOut", "Zoom -"),
        (ActionType.Browser, "Back", "Indietro"), (ActionType.Browser, "Forward", "Avanti"),
        (ActionType.Browser, "Reload", "Aggiorna"), (ActionType.Browser, "HardReload", "Aggiorna senza cache"),
        (ActionType.Browser, "Stop", "Interrompi caricamento"), (ActionType.Browser, "Home", "Pagina iniziale"),
        (ActionType.Browser, "Address", "Barra degli indirizzi"), (ActionType.Browser, "Find", "Trova nella pagina"),
        (ActionType.Browser, "NewTab", "Nuova scheda"), (ActionType.Browser, "CloseTab", "Chiudi scheda"),
        (ActionType.Browser, "ReopenTab", "Riapri scheda chiusa"), (ActionType.Browser, "NextTab", "Scheda successiva"),
        (ActionType.Browser, "PrevTab", "Scheda precedente"), (ActionType.Browser, "FirstTab", "Prima scheda"),
        (ActionType.Browser, "LastTab", "Ultima scheda"), (ActionType.Browser, "DuplicateTab", "Duplica scheda"),
        (ActionType.Browser, "NewWindow", "Nuova finestra"), (ActionType.Browser, "Private", "Finestra privata / InPrivate"),
        (ActionType.Browser, "ZoomIn", "Zoom +"), (ActionType.Browser, "ZoomOut", "Zoom -"),
        (ActionType.Browser, "ZoomReset", "Zoom 100%"), (ActionType.Browser, "Bookmark", "Aggiungi ai preferiti"),
        (ActionType.Browser, "Bookmarks", "Gestione preferiti"), (ActionType.Browser, "History", "Cronologia"),
        (ActionType.Browser, "Downloads", "Download"), (ActionType.Browser, "DevTools", "Strumenti per sviluppatori"),
        (ActionType.Browser, "FullScreen", "Schermo intero"), (ActionType.Browser, "ScrollTop", "Inizio pagina"),
        (ActionType.Browser, "ScrollBottom", "Fine pagina"), (ActionType.Browser, "PageDown", "Pagina giù"),
        (ActionType.Browser, "PageUp", "Pagina su"),
    };

    /// <summary>Tasti del comando per il browser in primo piano (Chrome, Edge, Brave, Opera, Vivaldi, Firefox).</summary>
    public static string BrowserKeys(string cmd)
    {
        bool firefox = WindowTools.ForegroundProcess().Equals("firefox", StringComparison.OrdinalIgnoreCase);
        return cmd switch
        {
            "Back" => "Alt+Left", "Forward" => "Alt+Right", "Reload" => "F5", "HardReload" => "Ctrl+F5", "Stop" => "Esc",
            "Home" => "Alt+Home", "Address" => "Ctrl+L", "Find" => "Ctrl+F",
            "NewTab" => "Ctrl+T", "CloseTab" => "Ctrl+W", "ReopenTab" => "Ctrl+Shift+T", "NextTab" => "Ctrl+Tab",
            "PrevTab" => "Ctrl+Shift+Tab", "FirstTab" => "Ctrl+1", "LastTab" => "Ctrl+9",
            "DuplicateTab" => "Ctrl+L Alt+Enter",
            "NewWindow" => "Ctrl+N", "Private" => firefox ? "Ctrl+Shift+P" : "Ctrl+Shift+N",
            "ZoomIn" => "Ctrl+plus", "ZoomOut" => "Ctrl+minus", "ZoomReset" => "Ctrl+0",
            "Bookmark" => "Ctrl+D", "Bookmarks" => "Ctrl+Shift+O", "History" => "Ctrl+H",
            "Downloads" => firefox ? "Ctrl+Shift+Y" : "Ctrl+J", "DevTools" => "F12", "FullScreen" => "F11",
            "ScrollTop" => "Home", "ScrollBottom" => "End", "PageDown" => "PageDown", "PageUp" => "PageUp",
            _ => throw new ArgumentException(cmd),
        };
    }

    public Task RunAsync(ActionDef a) => Task.Run(async () =>
    {
        try { await Run(a); }
        catch (Exception ex) { Log.Write($"Azione {a.Summary}: {ex.Message}"); }
    });

    async Task Run(ActionDef a)
    {
        switch (a.Type)
        {
            case ActionType.None: break;
            case ActionType.Hotkey: InputSim.SendCombo(a.Keys); break;
            case ActionType.Text: InputSim.TypeText(a.Text); break;
            case ActionType.Launch: Launch(a); break;
            case ActionType.Url:
            case ActionType.Folder:
                Shell(Environment.ExpandEnvironmentVariables(a.Path), "");
                break;
            case ActionType.Command:
                var psi = new ProcessStartInfo("powershell.exe",
                    $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"{a.Path.Replace("\"", "\\\"")}\"")
                {
                    UseShellExecute = a.RunAsAdmin,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                if (a.RunAsAdmin) psi.Verb = "runas";
                Process.Start(psi);
                break;
            case ActionType.Media: await _media.CommandAsync(a.Keys); break;
            case ActionType.Volume:
                switch (a.Keys)
                {
                    case "Up": AudioControl.ChangeVolume(a.Value > 0 ? a.Value : 5); break;
                    case "Down": AudioControl.ChangeVolume(-(a.Value > 0 ? a.Value : 5)); break;
                    case "Mute": AudioControl.ToggleMute(); break;
                    case "Set": AudioControl.SetVolume(a.Value); break;
                }
                AudioChanged?.Invoke();
                break;
            case ActionType.Mic:
                AudioControl.ToggleMute(mic: true);
                AudioChanged?.Invoke();
                break;
            case ActionType.System: SystemCmd(a.Keys); break;
            case ActionType.Clipboard:
                InputSim.SendCombo(a.Keys switch
                {
                    "Copy" => "Ctrl+C", "Cut" => "Ctrl+X", "Paste" => "Ctrl+V", "PastePlain" => "Ctrl+Shift+V",
                    "Undo" => "Ctrl+Z", "Redo" => "Ctrl+Y", "SelectAll" => "Ctrl+A", "Save" => "Ctrl+S",
                    "Find" => "Ctrl+F", "Print" => "Ctrl+P", "New" => "Ctrl+N", "Open" => "Ctrl+O",
                    _ => throw new ArgumentException(a.Keys),
                });
                break;
            case ActionType.Window:
                switch (a.Keys)
                {
                    case "Close" or "Minimize" or "Maximize" or "Restore": WindowTools.ForegroundCommand(a.Keys); break;
                    default:
                        InputSim.SendCombo(a.Keys switch
                        {
                            "SnapLeft" => "Win+Left", "SnapRight" => "Win+Right", "Switch" => "Alt+Tab", "TaskView" => "Win+Tab",
                            "NewTab" => "Ctrl+T", "CloseTab" => "Ctrl+W", "ReopenTab" => "Ctrl+Shift+T", "NextTab" => "Ctrl+Tab",
                            "PrevTab" => "Ctrl+Shift+Tab", "Refresh" => "F5", "FullScreen" => "F11", "ZoomIn" => "Ctrl+plus",
                            "ZoomOut" => "Ctrl+minus",
                            _ => throw new ArgumentException(a.Keys),
                        });
                        break;
                }
                break;
            case ActionType.Browser: InputSim.SendCombo(BrowserKeys(a.Keys)); break;
            case ActionType.Macro: await RunMacro(a.Text); break;
        }
    }

    /// <summary>Macro: una riga per passo.
    ///   keys Ctrl+C        combinazione di tasti
    ///   text Ciao!         digita un testo
    ///   wait 500           pausa in millisecondi
    ///   run notepad.exe    avvia un programma o apre un file/indirizzo
    ///   media PlayPause    comando multimediale (anche volume Up/Down/Mute, system Lock...)
    /// Le righe vuote e quelle che iniziano con # sono ignorate.</summary>
    public static readonly string MacroHelp =
        "Una riga per passo:\n  keys Ctrl+C\n  text Testo da digitare\n  wait 500\n  run notepad.exe\n  media PlayPause | volume Up | system Lock | window Close | browser NewTab";

    async Task RunMacro(string script)
    {
        foreach (var raw in script.Split('\n'))
        {
            var line = raw.Trim('\r', ' ', '\t');
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var sp = line.IndexOf(' ');
            var cmd = (sp < 0 ? line : line[..sp]).ToLowerInvariant();
            var arg = sp < 0 ? "" : line[(sp + 1)..].Trim();
            switch (cmd)
            {
                case "keys": InputSim.SendCombo(arg); break;
                case "text": InputSim.TypeText(arg.Replace("\\n", "\n")); break;
                case "wait": await Task.Delay(int.TryParse(arg, out var ms) ? ms : 100); break;
                case "run": Shell(Environment.ExpandEnvironmentVariables(arg), ""); break;
                case "media": await Run(new ActionDef { Type = ActionType.Media, Keys = arg }); break;
                case "volume": await Run(new ActionDef { Type = ActionType.Volume, Keys = arg }); break;
                case "system": await Run(new ActionDef { Type = ActionType.System, Keys = arg }); break;
                case "window": await Run(new ActionDef { Type = ActionType.Window, Keys = arg }); break;
                case "browser": await Run(new ActionDef { Type = ActionType.Browser, Keys = arg }); break;
                default: throw new ArgumentException($"passo sconosciuto: {cmd}");
            }
            await Task.Delay(40);
        }
    }

    static void Shell(string target, string args) =>
        Process.Start(new ProcessStartInfo(target, args) { UseShellExecute = true });

    static void Launch(ActionDef a)
    {
        var path = Environment.ExpandEnvironmentVariables(a.Path);
        if (a.FocusIfRunning && WindowTools.Focus(WindowTools.ProcessNameFor(path))) return;
        var psi = new ProcessStartInfo(path, a.Args) { UseShellExecute = true };
        if (!string.IsNullOrWhiteSpace(a.WorkDir)) psi.WorkingDirectory = Environment.ExpandEnvironmentVariables(a.WorkDir);
        else if (File.Exists(path)) psi.WorkingDirectory = Path.GetDirectoryName(path)!;
        if (a.RunAsAdmin) psi.Verb = "runas";
        Process.Start(psi);
    }

    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    static void SystemCmd(string cmd)
    {
        switch (cmd)
        {
            case "Lock": LockWorkStation(); break;
            case "Sleep": SetSuspendState(false, false, false); break;
            case "Shutdown": Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
            case "Restart": Process.Start(new ProcessStartInfo("shutdown", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
            case "Logoff": ExitWindowsEx(0, 0); break;
            case "ShowDesktop": InputSim.SendCombo("Win+D"); break;
            case "Screenshot": InputSim.SendCombo("Win+Shift+S"); break;
            case "TaskManager": InputSim.SendCombo("Ctrl+Shift+Esc"); break;
            case "Explorer": InputSim.SendCombo("Win+E"); break;
            case "Run": InputSim.SendCombo("Win+R"); break;
            case "Settings": InputSim.SendCombo("Win+I"); break;
            case "Notifications": InputSim.SendCombo("Win+N"); break;
            case "EmojiPanel": InputSim.SendCombo("Win+."); break;
            case "ClipboardHistory": InputSim.SendCombo("Win+V"); break;
            case "NewDesktop": InputSim.SendCombo("Ctrl+Win+D"); break;
            case "NextDesktop": InputSim.SendCombo("Ctrl+Win+Right"); break;
            case "PrevDesktop": InputSim.SendCombo("Ctrl+Win+Left"); break;
            case "MonitorOff": SendMessage((IntPtr)0xFFFF, 0x0112, (IntPtr)0xF170, (IntPtr)2); break;
            default: throw new ArgumentException(cmd);
        }
    }
}
