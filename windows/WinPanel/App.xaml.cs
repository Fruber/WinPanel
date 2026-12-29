using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using WinPanel.Model;
using WinPanel.Panel;
using WinPanel.Views;
using Forms = System.Windows.Forms;

namespace WinPanel;

public partial class App : Application
{
    public static Agent Agent { get; private set; } = null!;
    Forms.NotifyIcon? _tray;
    MainWindow? _win;
    Mutex? _mutex;
    EventWaitHandle? _showEvent;

    /// <summary>Esegue sul thread dell'interfaccia (rendering delle icone WPF).</summary>
    public static Task<T> OnUi<T>(Func<T> f) => Current.Dispatcher.InvokeAsync(f).Task;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // riga di comando: WinPanel.exe --notify "Titolo" "Testo" [App]  -> inoltra all'istanza in esecuzione
        if (e.Args.Length >= 2 && e.Args[0] == "--notify")
        {
            SendNotifyToRunning(e.Args);
            Shutdown();
            return;
        }

        // riavvio (cambio lingua): l'istanza precedente si sta chiudendo e libera porte e mutex
        if (e.Args.Contains("--restarted")) Thread.Sleep(1500);
        _mutex = new Mutex(true, "WinPanel.SingleInstance", out bool first);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "WinPanel.Show");
        if (!first)
        {
            _showEvent.Set();   // porta in primo piano l'istanza gia' aperta
            Shutdown();
            return;
        }
        var t = new Thread(() =>
        {
            while (_showEvent.WaitOne()) Dispatcher.Invoke(ShowEditor);
        }) { IsBackground = true };
        t.Start();

        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Write(Loc.T($"Errore: {ex.Exception}", $"Error: {ex.Exception}"));
            MessageBox.Show(ex.Exception.Message, "WinPanel", MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        var cfg = AppConfig.Load();
        cfg.Save();   // salva anche le pagine aggiunte dalle migrazioni
        if (cfg.StartWithWindows) SetStartWithWindows(true);   // aggiorna percorso e nome della voce di avvio
        Agent = new Agent(cfg);
        Agent.Link.StateChanged += () => Dispatcher.BeginInvoke(UpdateTray);
        Agent.UserNotice += (title, text) => Dispatcher.BeginInvoke(() => _tray?.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.Info));
        SetupTray();
        _ = Agent.StartAsync();

        bool minimized = cfg.StartMinimized && e.Args.Contains("--minimized");
        if (!minimized) ShowEditor();
    }

    static void SendNotifyToRunning(string[] args)
    {
        try
        {
            var cfg = AppConfig.Load();
            var body = new JsonObject { ["title"] = args[1], ["body"] = args.Length > 2 ? args[2] : "", ["app"] = args.Length > 3 ? args[3] : "WinPanel" };
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            http.PostAsync($"http://localhost:{cfg.HttpPort}/notify",
                new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")).Wait();
        }
        catch { }
    }

    void SetupTray()
    {
        Icon icon;
        try
        {
            var s = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))!.Stream;
            icon = new Icon(s);
        }
        catch { icon = SystemIcons.Application; }
        _tray = new Forms.NotifyIcon { Icon = icon, Visible = true, Text = "WinPanel" };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Loc.T("Apri editor", "Open editor"), null, (_, _) => ShowEditor());
        menu.Items.Add(Loc.T("Sincronizza pannello", "Sync panel"), null, (_, _) => _ = Agent.Link.SyncAsync(true));
        menu.Items.Add(Loc.T("Riconnetti", "Reconnect"), null, (_, _) => Agent.Link.Reconnect());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(Loc.T("Esci", "Exit"), null, (_, _) => ExitApp());
        _tray.ContextMenuStrip = menu;
        _tray.DoubleClick += (_, _) => ShowEditor();
        UpdateTray();
    }

    void UpdateTray()
    {
        if (_tray == null) return;
        var l = Agent.Link;
        var text = l.State switch
        {
            LinkState.Connected or LinkState.Syncing => $"WinPanel - {l.Info?.Name} via {l.Channel}",
            LinkState.Searching => Loc.T("WinPanel - ricerca del pannello...", "WinPanel - looking for the panel..."),
            _ => Loc.T("WinPanel - pannello non collegato", "WinPanel - panel not connected"),
        };
        _tray.Text = text.Length > 63 ? text[..63] : text;
    }

    public void ShowEditor()
    {
        if (_win == null)
        {
            _win = new MainWindow();
            _win.Closed += (_, _) => _win = null;
        }
        _win.Show();
        if (_win.WindowState == WindowState.Minimized) _win.WindowState = WindowState.Normal;
        _win.Activate();
    }

    /// <summary>Chiude e riapre WinPanel (per esempio dopo il cambio di lingua).</summary>
    public static void Restart()
    {
        var app = (App)Current;
        app._mutex?.ReleaseMutex();
        app._mutex?.Dispose();
        app._mutex = null;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!, "--restarted") { UseShellExecute = false });
        app.ExitApp();
    }

    public void ExitApp()
    {
        Agent.Stop();
        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        Shutdown();
    }

    public static void SetStartWithWindows(bool on)
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
        if (k == null) return;
        k.DeleteValue("WinDisplay", false);   // voce del vecchio nome
        if (on) k.SetValue("WinPanel", $"\"{Environment.ProcessPath}\" --minimized");
        else k.DeleteValue("WinPanel", false);
    }
}
