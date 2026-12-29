using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using WinPanel.Model;
using WinPanel.Panel;
using WinPanel.Services;

namespace WinPanel.Views;

/// <summary>Connessione (USB, WiFi, Bluetooth), WiFi del pannello, nome, Bluetooth, firmware, opzioni dell'app.</summary>
public sealed class DeviceWindow : Window
{
    readonly AppConfig _edit;   // copia dell'editor
    public bool ConfigChanged { get; private set; }
    readonly TextBlock _info = new() { TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
    readonly ComboBox _mode = new(), _port = new(), _ble = new();
    readonly TextBox _host = new(), _ssid = new(), _name = new();
    readonly PasswordBox _pass = new() { Padding = new Thickness(6, 5, 6, 5) };
    readonly CheckBox _bleOn = new() { Content = Loc.T("Bluetooth attivo sul pannello", "Bluetooth on the panel") };
    readonly ProgressBar _bar = new() { Height = 6, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    readonly TextBlock _claudeStatus = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };

    void RefreshClaude()
    {
        var (hooks, sl, other) = ClaudeIntegration.Status();
        _claudeStatus.Text = $"Hook: {(hooks ? Loc.T("installati", "installed") : Loc.T("non installati", "not installed"))}  ·  status line: " +
            (sl ? Loc.T("di WinPanel", "WinPanel's") : other ? Loc.T("già presente (non di WinPanel): limiti del piano non disponibili", "already present (not WinPanel's): plan limits not available") : Loc.T("assente", "none"));
    }

    readonly CheckBox _webOn = new() { Content = Loc.T("Attiva il pannello web nella rete locale", "Enable the web panel on the local network") };
    readonly TextBlock _webStatus = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), LineHeight = 20 };
    readonly ComboBox _webAddr = new() { MinWidth = 320 };
    readonly Image _webQr = new() { Width = 180, Height = 180, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
    readonly StackPanel _webBody = new();

    readonly TextBlock _msg = new() { Foreground = (Brush)Application.Current.Resources["Muted"], TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

    static AppConfig Live => App.Agent.Config;
    static PanelLink Link => App.Agent.Link;

    public DeviceWindow(AppConfig edit)
    {
        _edit = edit;
        Title = Loc.T("Pannello e connessione", "Panel and connection");
        Width = 720;
        Height = 780;
        Background = (Brush)Application.Current.Resources["Bg"];
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new StackPanel { Margin = new Thickness(20) };
        var sv = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Content = sv;

        // --- stato
        root.Children.Add(Card(Loc.T("Stato", "Status"), _info, Row(Btn(Loc.T("Sincronizza tutto", "Sync everything"), async () => { await Link.SyncAsync(true); Refresh(); }),
            Btn(Loc.T("Riconnetti", "Reconnect"), () => { Link.Reconnect(); return Task.CompletedTask; }),
            Btn(Loc.T("Riavvia pannello", "Restart panel"), async () => await Link.RebootAsync()),
            Btn(Loc.T("Schermata", "Screenshot"), CaptureScreen))));

        // --- connessione
        foreach (var m in Enum.GetValues<ConnectionMode>())
            _mode.Items.Add(new ComboBoxItem
            {
                Tag = m,
                Content = m switch
                {
                    ConnectionMode.Auto => Loc.T("Automatica (USB, poi WiFi, poi Bluetooth)", "Automatic (USB, then WiFi, then Bluetooth)"),
                    ConnectionMode.Usb => Loc.T("Solo USB", "USB only"), ConnectionMode.Wifi => Loc.T("Solo WiFi", "WiFi only"), _ => Loc.T("Solo Bluetooth", "Bluetooth only"),
                },
            });
        _mode.SelectedItem = _mode.Items.Cast<ComboBoxItem>().First(i => (ConnectionMode)i.Tag == Live.Mode);
        _port.Items.Add(new ComboBoxItem { Content = Loc.T("Automatica (schede Espressif)", "Automatic (Espressif boards)"), Tag = "" });
        foreach (var p in System.IO.Ports.SerialPort.GetPortNames().OrderBy(p => p)) _port.Items.Add(new ComboBoxItem { Content = p, Tag = p });
        _port.SelectedItem = _port.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == Live.ComPort) ?? _port.Items[0];
        _host.Text = Live.WifiHost;
        _ble.Items.Add(new ComboBoxItem { Content = Live.BleAddress == 0 ? Loc.T("Il primo trovato", "The first one found") : Loc.T($"Indirizzo {Live.BleAddress:X12}", $"Address {Live.BleAddress:X12}"), Tag = Live.BleAddress });
        if (Live.BleAddress != 0) _ble.Items.Add(new ComboBoxItem { Content = Loc.T("Il primo trovato", "The first one found"), Tag = 0UL });
        _ble.SelectedIndex = 0;

        root.Children.Add(Card(Loc.T("Connessione al pannello", "Connection to the panel"),
            Cap(Loc.T("MODALITÀ", "MODE")), _mode,
            Cap(Loc.T("PORTA USB", "USB PORT")), _port,
            Cap(Loc.T("INDIRIZZO WIFI (VUOTO = RICERCA AUTOMATICA IN RETE)", "WIFI ADDRESS (EMPTY = AUTOMATIC NETWORK DISCOVERY)")), RowFill(_host, Btn(Loc.T("Cerca in rete", "Search network"), DiscoverWifi)),
            Cap(Loc.T("PANNELLO BLUETOOTH", "BLUETOOTH PANEL")), RowFill(_ble, Btn(Loc.T("Cerca", "Search"), ScanBle)),
            Row(Btn(Loc.T("Applica", "Apply"), ApplyConnection, true))));

        // --- WiFi del pannello
        _ssid.Text = CurrentSsid();
        root.Children.Add(Card(Loc.T("WiFi del pannello", "Panel WiFi"),
            new TextBlock { Text = Loc.T("Le credenziali si inviano al pannello mentre è collegato via USB o Bluetooth. Lascia vuoto il nome della rete per spegnere il WiFi.", "The credentials are sent to the panel while it is connected over USB or Bluetooth. Leave the network name empty to turn the WiFi off."), TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["Muted"] },
            Cap(Loc.T("RETE (SSID)", "NETWORK (SSID)")), _ssid, Cap("PASSWORD"), _pass,
            Row(Btn(Loc.T("Invia al pannello", "Send to panel"), SendWifi, true))));

        // --- pannello
        _name.Text = Link.Info?.Name ?? "";
        _bleOn.IsChecked = Link.Info?.Ble ?? true;
        root.Children.Add(Card(Loc.T("Pannello", "Panel"),
            Cap(Loc.T("NOME (BLUETOOTH E RETE)", "NAME (BLUETOOTH AND NETWORK)")), _name, _bleOn,
            new TextBlock { Text = Loc.T("Il pannello si riavvia per applicare nome e Bluetooth.", "The panel restarts to apply the name and Bluetooth."), Foreground = (Brush)Application.Current.Resources["Muted"], FontSize = 11 },
            Row(Btn(Loc.T("Applica al pannello", "Apply to panel"), ApplyPanel))));

        // --- firmware
        _fwInfo.TextWrapping = TextWrapping.Wrap;
        _flashLog.Visibility = Visibility.Collapsed;
        root.Children.Add(Card("Firmware",
            _fwInfo,
            Row(Btn(Loc.T("Scegli file...", "Choose file..."), ChooseFirmware), Btn(Loc.T("Aggiorna (OTA)", "Update (OTA)"), UpdateFirmware, true), Btn(Loc.T("Ripristino di fabbrica", "Factory reset"), FactoryReset)),
            Cap(Loc.T("RICARICA DA ZERO VIA USB (ANCHE PANNELLI CON ALTRO FIRMWARE O ALTRE PARTIZIONI)", "FULL REFLASH OVER USB (ALSO PANELS WITH OTHER FIRMWARE OR PARTITIONS)")),
            RowFill(_flashPort, Btn(Loc.T("Cancella e ricarica", "Erase and flash"), EraseAndFlash)),
            new TextBlock
            {
                Text = Loc.T("Cancella tutta la flash e scrive bootloader, partizioni e firmware con esptool. Pagine e icone vengono reinviate " +
                       "da sole; WiFi e nome del pannello vanno reimpostati.",
                       "Erases the whole flash and writes bootloader, partitions and firmware with esptool. Pages and icons are sent again " +
                       "automatically; the panel WiFi and name must be set again."),
                TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["Muted"], FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0),
            },
            _flashLog));
        _fw = FirmwareImage.FindLatest();
        RefreshPorts();
        RefreshFirmware();

        // --- Claude Code
        _claudeStatus.Foreground = (Brush)Application.Current.Resources["Muted"];
        root.Children.Add(Card("Claude Code",
            new TextBlock
            {
                Text = Loc.T("L'integrazione aggiunge a ~/.claude/settings.json degli hook HTTP verso WinPanel (stato delle sessioni) " +
                       "e, se non ne hai già una, una status line (limiti del piano a 5 ore e settimanali, modello, contesto). " +
                       "Prima di scrivere viene salvata una copia del file.",
                       "The integration adds to ~/.claude/settings.json HTTP hooks to WinPanel (session status) " +
                       "and, if you do not have one yet, a status line (5-hour and weekly plan limits, model, context). " +
                       "A copy of the file is saved before writing."),
                TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["Muted"],
            },
            _claudeStatus,
            Opt(Loc.T("Notifica sul pannello quando Claude aspetta una risposta", "Notify on the panel when Claude is waiting for an answer"), Live.ClaudeNotify, v => Live.ClaudeNotify = v),
            Opt(Loc.T("Mostra la pagina Claude Code quando Claude aspetta una risposta", "Show the Claude Code page when Claude is waiting for an answer"), Live.ClaudeAutoPage, v => Live.ClaudeAutoPage = v),
            Row(Btn(Loc.T("Installa integrazione", "Install integration"), () => { _msg.Text = ClaudeIntegration.Install(Live.HttpPort); RefreshClaude(); return Task.CompletedTask; }, true),
                Btn(Loc.T("Rimuovi", "Remove"), () => { _msg.Text = ClaudeIntegration.Uninstall(); RefreshClaude(); return Task.CompletedTask; }))));
        RefreshClaude();

        // --- pannello web
        _webStatus.Foreground = (Brush)Application.Current.Resources["Muted"];
        _webOn.IsChecked = Live.WebEnabled;
        _webOn.Click += async (_, _) => await ToggleWeb(_webOn.IsChecked == true);
        _webAddr.SelectionChanged += (_, _) => RefreshQr();
        _webBody.Children.Add(Cap(Loc.T("Indirizzo da aprire sul tablet o sul telefono (stessa rete WiFi): per nome del PC o per IP", "Address to open on the tablet or phone (same WiFi network): by PC name or by IP")));
        _webBody.Children.Add(_webAddr);
        _webBody.Children.Add(_webQr);
        _webBody.Children.Add(Row(
            Btn(Loc.T("Apri nel browser", "Open in browser"), () => { if (CurrentWebUrl() is { } u) Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); return Task.CompletedTask; }),
            Btn(Loc.T("Copia indirizzo", "Copy address"), () => { if (CurrentWebUrl() is { } u) { Clipboard.SetText(u); _msg.Text = Loc.T("Indirizzo copiato.", "Address copied."); } return Task.CompletedTask; }),
            Btn(Loc.T("Apri porta nel firewall", "Open firewall port"), async () => { _msg.Text = await FirewallRule.AddAsync(Live.WebPort); RefreshWeb(); }),
            Btn(Loc.T("Nuovo codice", "New code"), () =>
            {
                Live.WebKey = WebPanel.NewKey();
                Live.Save();
                App.Agent.RestartWeb();
                _msg.Text = Loc.T("Nuovo codice creato: i dispositivi collegati devono riaprire l'indirizzo o scansionare di nuovo il QR.", "New code created: connected devices must reopen the address or scan the QR again.");
                RefreshWeb();
                return Task.CompletedTask;
            })));
        root.Children.Add(Card(Loc.T("Pannello web (tablet e telefoni)", "Web panel (tablets and phones)"),
            new TextBlock
            {
                Text = Loc.T("Usa un tablet o un telefono come pannello: stesse pagine, pulsanti, stato, multimedia, notifiche e Claude. " +
                       "Si apre nel browser (anche a tutto schermo dalla schermata Home), senza installare nulla. " +
                       "L'indirizzo contiene un codice di accesso: chi non ce l'ha non può usare i pulsanti.",
                       "Use a tablet or a phone as a panel: same pages, buttons, status, media, notifications and Claude. " +
                       "It opens in the browser (also full screen from the Home screen), with nothing to install. " +
                       "The address contains an access code: without it nobody can use the buttons."),
                TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["Muted"],
            },
            _webOn, _webStatus, _webBody));
        App.Agent.Web.ClientsChanged += OnWebClients;
        Closed += (_, _) => App.Agent.Web.ClientsChanged -= OnWebClients;
        RefreshWeb();

        // --- opzioni dell'app
        var startWin = Opt(Loc.T("Avvia WinPanel con Windows", "Start WinPanel with Windows"), Live.StartWithWindows, v => { Live.StartWithWindows = v; App.SetStartWithWindows(v); });
        var notif = Opt(Loc.T("Inoltra le notifiche di Windows al pannello", "Forward Windows notifications to the panel"), Live.ForwardNotifications, v => Live.ForwardNotifications = v);
        var auto = Opt(Loc.T("Cambia pagina in base al programma in primo piano", "Switch page based on the program in the foreground"), Live.AutoPageSwitch, v => Live.AutoPageSwitch = v);
        // lingua dell'interfaccia (anche del pannello e del pannello web): si applica al riavvio
        var lang = new ComboBox { Margin = new Thickness(0, 4, 0, 0), Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (code, label) in new[] { ("", $"Automatica / Automatic ({(Loc.Auto() == "it" ? "Italiano" : "English")})"), ("it", "Italiano"), ("en", "English") })
            lang.Items.Add(new ComboBoxItem { Content = label, Tag = code });
        lang.SelectedItem = lang.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == Live.Language);
        lang.SelectionChanged += (_, _) =>
        {
            var code = (string)((ComboBoxItem)lang.SelectedItem).Tag;
            if (code == Live.Language) return;
            Live.Language = code;
            _edit.Language = code;
            Live.Save();
            var next = code != "" ? code : Loc.Auto();
            _msg.Text = next == Loc.Lang ? "" : next == "it"
                ? "Riavvia WinPanel per usare l'italiano (anche sul pannello e sul pannello web)."
                : "Restart WinPanel to switch to English (also on the panel and the web panel).";
        };
        var langRow = new StackPanel();
        langRow.Children.Add(Cap(Loc.T("LINGUA / LANGUAGE", "LANGUAGE / LINGUA")));
        langRow.Children.Add(lang);
        langRow.Children.Add(Row(Btn(Loc.T("Riavvia WinPanel", "Restart WinPanel"), () => { App.Restart(); return Task.CompletedTask; })));
        var autoFw = Opt(Loc.T("Aggiorna da solo il firmware del pannello se è più vecchio di quello dell'app", "Update the panel firmware automatically if it is older than the app's"), Live.AutoUpdateFirmware,
            v => Live.AutoUpdateFirmware = v);
        root.Children.Add(Card(Loc.T("Applicazione", "Application"), langRow, startWin, notif, auto, autoFw,
            new TextBlock
            {
                Text = Loc.T($"Lettura notifiche di Windows: {App.Agent.Notifications.ListenerStatus}.\nAPI locale: http://localhost:{Live.HttpPort}/notify?title=Ciao&body=Testo  (anche POST JSON), /page?id=..., /state?id=...&on=true&sub=...",
                             $"Reading Windows notifications: {App.Agent.Notifications.ListenerStatus}.\nLocal API: http://localhost:{Live.HttpPort}/notify?title=Hello&body=Text  (also POST JSON), /page?id=..., /state?id=...&on=true&sub=..."),
                TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["Muted"], FontSize = 11, Margin = new Thickness(0, 6, 0, 0),
            },
            Row(Btn(Loc.T("Apri cartella dati", "Open data folder"), () => { Process.Start("explorer.exe", AppConfig.Folder); return Task.CompletedTask; }))));

        root.Children.Add(_bar);
        root.Children.Add(_msg);

        Link.StateChanged += OnLinkChanged;
        Closed += (_, _) => Link.StateChanged -= OnLinkChanged;
        Refresh();
    }

    void OnWebClients() => Dispatcher.BeginInvoke(RefreshWebStatus);

    async Task ToggleWeb(bool on)
    {
        Live.WebEnabled = on;
        _edit.WebEnabled = on;
        Live.Save();
        App.Agent.RestartWeb();
        _edit.WebKey = Live.WebKey;
        RefreshWeb();
        if (on && App.Agent.Web.Running && !await FirewallRule.ExistsAsync(Live.WebPort))
        {
            _msg.Text = Loc.T($"Per raggiungere il pannello web dagli altri dispositivi serve aprire la porta {Live.WebPort} nel firewall di Windows: conferma la richiesta di amministratore.",
                              $"To reach the web panel from other devices port {Live.WebPort} must be opened in Windows Firewall: confirm the administrator request.");
            _msg.Text = await FirewallRule.AddAsync(Live.WebPort);
            RefreshWebStatus();
        }
    }

    string? CurrentWebUrl() => (_webAddr.SelectedItem as ComboBoxItem)?.Tag as string;

    void RefreshWeb()
    {
        var web = App.Agent.Web;
        _webBody.Visibility = Live.WebEnabled && web.Running ? Visibility.Visible : Visibility.Collapsed;
        var prev = _webAddr.SelectedIndex;
        _webAddr.Items.Clear();
        if (web.Running)
            foreach (var ip in WebPanel.LocalHosts())
            {
                var url = web.UrlFor(ip);
                _webAddr.Items.Add(new ComboBoxItem { Content = url, Tag = url });
            }
        if (_webAddr.Items.Count > 0) _webAddr.SelectedIndex = prev >= 0 && prev < _webAddr.Items.Count ? prev : 0;
        RefreshQr();
        RefreshWebStatus();
    }

    async void RefreshWebStatus()
    {
        var web = App.Agent.Web;
        if (!Live.WebEnabled) { _webStatus.Text = Loc.T("Spento.", "Off."); return; }
        if (!web.Running) { _webStatus.Text = Loc.T($"Non avviato: {web.Error}", $"Not started: {web.Error}"); return; }
        var n = web.ClientCount;
        var fw = await FirewallRule.ExistsAsync(Live.WebPort);
        _webStatus.Text = Loc.T($"Attivo sulla porta {web.Port}.  Dispositivi collegati: ", $"Running on port {web.Port}.  Connected devices: ") +
                          (n == 0 ? Loc.T("nessuno", "none") : $"{n} ({string.Join(", ", web.ClientAddresses.Distinct())})") +
                          (fw ? Loc.T("\nFirewall di Windows: porta aperta per le reti private.", "\nWindows Firewall: port open for private networks.")
                              : Loc.T("\nFirewall di Windows: porta non aperta, gli altri dispositivi potrebbero non raggiungere il PC.", "\nWindows Firewall: port not open, other devices may not reach the PC."));
    }

    void RefreshQr()
    {
        var url = CurrentWebUrl();
        if (url == null) { _webQr.Source = null; return; }
        var png = new QRCoder.PngByteQRCode(new QRCoder.QRCodeGenerator().CreateQrCode(url, QRCoder.QRCodeGenerator.ECCLevel.M)).GetGraphic(8);
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.StreamSource = new MemoryStream(png);
        bi.EndInit();
        _webQr.Source = bi;
    }

    void OnLinkChanged() => Dispatcher.BeginInvoke(() => { Refresh(); RefreshFirmware(); });

    void Refresh()
    {
        var i = Link.Info;
        if (!Link.IsConnected || i == null)
        {
            _info.Text = Loc.T("Pannello non collegato.\nCollegalo con il cavo USB-C: viene trovato automaticamente. Poi puoi configurare il WiFi qui sotto.", "Panel not connected.\nConnect it with the USB-C cable: it is found automatically. Then you can set up its WiFi below.");
            return;
        }
        var wifi = i.Wifi switch
        {
            "connected" => Loc.T($"connesso a «{i.Ssid}», IP {i.Ip}", $"connected to “{i.Ssid}”, IP {i.Ip}"),
            "connecting" => Loc.T($"connessione a «{i.Ssid}»...", $"connecting to “{i.Ssid}”..."),
            "failed" => Loc.T($"errore di connessione a «{i.Ssid}»", $"cannot connect to “{i.Ssid}”"),
            _ => Loc.T("spento", "off"),
        };
        _info.Text = Loc.T($"Pannello: {i.Name}   (id {i.Id})\nFirmware: {i.Fw}\nCollegato via: {Link.Channel}\nWiFi del pannello: {wifi}\nBluetooth: ",
                           $"Panel: {i.Name}   (id {i.Id})\nFirmware: {i.Fw}\nConnected via: {Link.Channel}\nPanel WiFi: {wifi}\nBluetooth: ") + $" {(i.Ble ? Loc.T("attivo", "on") : Loc.T("spento", "off"))}";
    }

    // ------------------------------------------------------------------ helper per l'interfaccia

    static Border Card(string title, params UIElement[] children)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["Header"] });
        foreach (var c in children) sp.Children.Add(c);
        return new Border
        {
            Background = (Brush)Application.Current.Resources["Panel"], CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 14), Child = sp,
        };
    }

    static TextBlock Cap(string t) => new() { Text = t, Style = (Style)Application.Current.Resources["Caption"] };

    static StackPanel Row(params UIElement[] c)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        foreach (var x in c) sp.Children.Add(x);
        return sp;
    }

    static DockPanel RowFill(FrameworkElement fill, Button right)
    {
        var dp = new DockPanel();
        right.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(right, Dock.Right);
        dp.Children.Add(right);
        dp.Children.Add(fill);
        return dp;
    }

    Button Btn(string text, Func<Task> act, bool primary = false)
    {
        var b = new Button { Content = text };
        if (primary) b.Style = (Style)Application.Current.Resources["Primary"];
        b.Click += async (_, _) =>
        {
            b.IsEnabled = false;
            try { await act(); }
            catch (Exception ex) { _msg.Text = ex.Message; }
            finally { b.IsEnabled = true; }
        };
        return b;
    }

    static CheckBox Opt(string text, bool value, Action<bool> set)
    {
        var cb = new CheckBox { Content = text, IsChecked = value };
        cb.Click += (_, _) => { set(cb.IsChecked == true); Live.Save(); };
        return cb;
    }

    // ------------------------------------------------------------------ azioni

    /// <summary>Salva in PNG quello che mostra lo schermo del pannello.</summary>
    async Task CaptureScreen()
    {
        if (!Link.IsConnected) { _msg.Text = Loc.T("Pannello non collegato.", "Panel not connected."); return; }
        var png = await Link.CaptureScreenAsync();
        var d = new SaveFileDialog
        {
            Filter = "PNG|*.png", FileName = $"winpanel-{DateTime.Now:yyyyMMdd-HHmmss}.png",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (d.ShowDialog(this) != true) return;
        File.WriteAllBytes(d.FileName, png);
        _msg.Text = Loc.T($"Schermata salvata: {d.FileName}", $"Screenshot saved: {d.FileName}");
    }

    Task ApplyConnection()
    {
        Live.Mode = (ConnectionMode)((ComboBoxItem)_mode.SelectedItem).Tag;
        Live.ComPort = (string)((ComboBoxItem)_port.SelectedItem).Tag;
        Live.WifiHost = _host.Text.Trim();
        Live.BleAddress = (ulong)((ComboBoxItem)_ble.SelectedItem).Tag;
        _edit.Mode = Live.Mode;
        _edit.ComPort = Live.ComPort;
        _edit.WifiHost = Live.WifiHost;
        _edit.BleAddress = Live.BleAddress;
        Live.Save();
        Link.Reconnect();
        _msg.Text = Loc.T("Impostazioni di connessione applicate: riconnessione in corso.", "Connection settings applied: reconnecting.");
        return Task.CompletedTask;
    }

    async Task DiscoverWifi()
    {
        _msg.Text = Loc.T("Ricerca dei pannelli in rete...", "Searching for panels on the network...");
        var found = await TcpTransport.DiscoverAsync(2000);
        if (found.Count == 0) { _msg.Text = Loc.T("Nessun pannello trovato in rete (il WiFi del pannello è configurato?).", "No panel found on the network (is the panel WiFi set up?)."); return; }
        _host.Text = found[0].Ip;
        _msg.Text = Loc.T("Trovati: ", "Found: ") + string.Join(", ", found.Select(f => $"{f.Name} ({f.Ip})"));
    }

    async Task ScanBle()
    {
        _msg.Text = Loc.T("Ricerca Bluetooth (5 secondi)...", "Bluetooth scan (5 seconds)...");
        var found = await BleTransport.ScanAsync(5000);
        _ble.Items.Clear();
        _ble.Items.Add(new ComboBoxItem { Content = Loc.T("Il primo trovato", "The first one found"), Tag = 0UL });
        foreach (var f in found) _ble.Items.Add(new ComboBoxItem { Content = $"{f.Name}  ({f.Rssi} dBm)", Tag = f.Address });
        _ble.SelectedIndex = found.Count > 0 ? 1 : 0;
        _msg.Text = found.Count == 0 ? Loc.T("Nessun pannello Bluetooth trovato.", "No Bluetooth panel found.") : Loc.T($"{found.Count} pannelli trovati. Premi Applica per usarlo.", $"{found.Count} panels found. Press Apply to use it.");
    }

    async Task SendWifi()
    {
        if (!Link.IsConnected) { _msg.Text = Loc.T("Collega prima il pannello (USB o Bluetooth).", "Connect the panel first (USB or Bluetooth)."); return; }
        await Link.SetWifiAsync(_ssid.Text.Trim(), _pass.Password);
        _msg.Text = _ssid.Text.Trim() == "" ? Loc.T("WiFi del pannello spento.", "Panel WiFi turned off.") : Loc.T("Credenziali inviate: il pannello si sta collegando alla rete.", "Credentials sent: the panel is connecting to the network.");
        await Task.Delay(6000);
        await Link.SendAsync(new JsonObject { ["t"] = "get_net" });
        await Task.Delay(500);
        Refresh();
    }

    async Task ApplyPanel()
    {
        if (!Link.IsConnected) { _msg.Text = Loc.T("Pannello non collegato.", "Panel not connected."); return; }
        var o = new JsonObject { ["ble"] = _bleOn.IsChecked == true };
        if (_name.Text.Trim() != "") o["name"] = _name.Text.Trim();
        await Link.SetPanelAsync(o);
        _msg.Text = Loc.T("Impostazioni inviate (il pannello si riavvia se sono cambiati nome o Bluetooth).", "Settings sent (the panel restarts if the name or Bluetooth changed).");
    }

    readonly TextBlock _fwInfo = new() { LineHeight = 20 };
    readonly ComboBox _flashPort = new();
    readonly TextBox _flashLog = new()
    {
        IsReadOnly = true, Height = 160, Margin = new Thickness(0, 8, 0, 0), FontFamily = new FontFamily("Cascadia Mono, Consolas"),
        FontSize = 11, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };
    FirmwareImage? _fw;

    void RefreshPorts()
    {
        _flashPort.Items.Clear();
        var esp = SerialTransport.CandidatePorts();
        foreach (var p in esp) _flashPort.Items.Add(new ComboBoxItem { Content = Loc.T($"{p} (scheda Espressif)", $"{p} (Espressif board)"), Tag = p });
        foreach (var p in System.IO.Ports.SerialPort.GetPortNames().Where(p => !esp.Contains(p)).OrderBy(p => p))
            _flashPort.Items.Add(new ComboBoxItem { Content = p, Tag = p });
        if (_flashPort.Items.Count > 0) _flashPort.SelectedIndex = 0;
    }

    void RefreshFirmware()
    {
        var panel = Link.IsConnected ? Link.Info?.Fw ?? "?" : Loc.T("non collegato", "not connected");
        _fwInfo.Text = _fw == null
            ? Loc.T($"Firmware del pannello: {panel}\nNessun firmware incluso nell'app: scegli un file winpanel.bin.", $"Panel firmware: {panel}\nNo firmware included in the app: choose a winpanel.bin file.")
            : Loc.T($"Firmware del pannello: {panel}\nDisponibile: {_fw.Project} {_fw.Version}, compilato il {_fw.Built:dd/MM/yyyy HH:mm}\n", $"Panel firmware: {panel}\nAvailable: {_fw.Project} {_fw.Version}, built on {_fw.Built:yyyy-MM-dd HH:mm}\n") +
              (_fw.IsBundled ? Loc.T("(incluso nell'app)", "(included in the app)") : _fw.Path) +
              (_fw.FlashArgsDir == null ? Loc.T("\n(per la ricarica da zero serve la cartella della build, con flash_args)", "\n(a full reflash needs the build folder, with flash_args)") : "");
    }

    Task ChooseFirmware()
    {
        var d = new OpenFileDialog { Filter = "Firmware WinPanel|winpanel.bin;*.bin", Title = Loc.T("Scegli il firmware (firmware/build/winpanel.bin)", "Choose the firmware (firmware/build/winpanel.bin)") };
        if (d.ShowDialog() == true)
        {
            try { _fw = FirmwareImage.Load(d.FileName); }
            catch (Exception ex) { _msg.Text = Loc.T($"File non valido: {ex.Message}", $"Invalid file: {ex.Message}"); }
        }
        RefreshFirmware();
        return Task.CompletedTask;
    }

    async Task FactoryReset()
    {
        if (!Link.IsConnected) { _msg.Text = Loc.T("Pannello non collegato.", "Panel not connected."); return; }
        if (MessageBox.Show(this, Loc.T("Cancellare dal pannello impostazioni (anche il WiFi), pagine e icone?\n" +
                "Il firmware resta; pagine e icone vengono reinviate quando si ricollega (via USB o Bluetooth).",
                "Erase settings (WiFi included), pages and icons from the panel?\n" +
                "The firmware stays; pages and icons are sent again when it reconnects (over USB or Bluetooth)."),
                "WinPanel", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        await Link.FactoryResetAsync();
        _msg.Text = Loc.T("Pannello azzerato: si riavvia e riceve di nuovo pagine e icone.", "Panel reset: it restarts and receives pages and icons again.");
    }

    async Task EraseAndFlash()
    {
        if (_fw == null || _fw.FlashArgsDir == null) { _msg.Text = Loc.T("Serve il firmware compilato (cartella firmware/build con flash_args).", "The built firmware is needed (firmware/build folder with flash_args)."); return; }
        if (_flashPort.SelectedItem is not ComboBoxItem it) { _msg.Text = Loc.T("Nessuna porta COM.", "No COM port."); return; }
        var port = (string)it.Tag;
        if (MessageBox.Show(this, Loc.T($"Cancellare TUTTA la flash della scheda su {port} e caricare {_fw.Project} {_fw.Version}?\n\n" +
                "Tutto ciò che contiene (firmware, impostazioni, dati) andrà perso. Usalo solo con una scheda WT32-SC01-PLUS.",
                $"Erase the WHOLE flash of the board on {port} and load {_fw.Project} {_fw.Version}?\n\n" +
                "Everything on it (firmware, settings, data) will be lost. Use it only with a WT32-SC01-PLUS board."),
                "WinPanel", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _flashLog.Visibility = Visibility.Visible;
        _flashLog.Clear();
        void Out(string line) => Dispatcher.BeginInvoke(() => { _flashLog.AppendText(line + Environment.NewLine); _flashLog.ScrollToEnd(); });
        await Link.SuspendAsync();   // libera la porta COM
        try
        {
            bool ok = await Flasher.EraseAndFlashAsync(port, _fw, Out);
            _msg.Text = ok ? Loc.T("Firmware caricato: il pannello si riavvia e riceve pagine e icone.", "Firmware loaded: the panel restarts and receives pages and icons.")
                           : Loc.T("Caricamento non riuscito (vedi messaggi). Se la scheda non risponde, tienila in modalità download (BOOT premuto all'accensione).",
                                   "Flashing failed (see the messages). If the board does not respond, put it in download mode (BOOT pressed at power-on).");
        }
        finally { Link.Resume(); }
    }

    async Task UpdateFirmware()
    {
        if (!Link.IsConnected) { _msg.Text = Loc.T("Pannello non collegato.", "Panel not connected."); return; }
        if (_fw == null) { await ChooseFirmware(); if (_fw == null) return; }
        if (!_fw.Project.Equals("winpanel", StringComparison.OrdinalIgnoreCase))
        {
            _msg.Text = Loc.T($"Il file è del progetto «{_fw.Project}», non WinPanel: usa la ricarica da zero.", $"The file belongs to the “{_fw.Project}” project, not WinPanel: use the full reflash.");
            return;
        }
        var cur = Link.Info?.Fw ?? "";
        var cmp = FirmwareImage.Compare(_fw.Version, cur);
        var question = cmp > 0 ? Loc.T($"Aggiornare il pannello da {cur} a {_fw.Version} via {Link.Channel}?", $"Update the panel from {cur} to {_fw.Version} via {Link.Channel}?")
            : cmp == 0 ? Loc.T($"Il pannello ha già la versione {cur}. Ricaricarla comunque via {Link.Channel}?", $"The panel already has version {cur}. Reload it anyway via {Link.Channel}?")
            : Loc.T($"Il file ({_fw.Version}) è PIÙ VECCHIO del firmware del pannello ({cur}). Installarlo comunque?", $"The file ({_fw.Version}) is OLDER than the panel firmware ({cur}). Install it anyway?");
        if (MessageBox.Show(this, question, "WinPanel", MessageBoxButton.YesNo,
                cmp > 0 ? MessageBoxImage.Question : MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _bar.Visibility = Visibility.Visible;
        _msg.Text = Loc.T("Aggiornamento in corso: non scollegare il pannello.", "Updating: do not disconnect the panel.");
        var prog = new Progress<int>(p => { _bar.Value = p; _msg.Text = Loc.T($"Aggiornamento: {p}%", $"Update: {p}%"); });
        try
        {
            await Link.UpdateFirmwareAsync(_fw.Data, prog);
            _msg.Text = Loc.T("Firmware inviato: il pannello si riavvia con la nuova versione.", "Firmware sent: the panel restarts with the new version.");
        }
        finally { _bar.Visibility = Visibility.Collapsed; }
    }

    /// <summary>Rete WiFi a cui e' collegato il PC (proposta come rete per il pannello).</summary>
    static string CurrentSsid()
    {
        try
        {
            var psi = new ProcessStartInfo("netsh", "wlan show interfaces") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEnd();
            var m = Regex.Match(o, @"^\s*SSID\s*:\s*(.+)$", RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }
        catch { return ""; }
    }
}
