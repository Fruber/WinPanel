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
    readonly CheckBox _bleOn = new() { Content = "Bluetooth attivo sul pannello" };
    readonly ProgressBar _bar = new() { Height = 6, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    readonly TextBlock _claudeStatus = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };

    void RefreshClaude()
    {
        var (hooks, sl, other) = ClaudeIntegration.Status();
        _claudeStatus.Text = $"Hook: {(hooks ? "installati" : "non installati")}  ·  status line: " +
            (sl ? "di WinPanel" : other ? "già presente (non di WinPanel): limiti del piano non disponibili" : "assente");
    }

    readonly CheckBox _webOn = new() { Content = "Attiva il pannello web nella rete locale" };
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
        Title = "Pannello e connessione";
        Width = 720;
        Height = 780;
        Background = (Brush)Application.Current.Resources["Bg"];
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new StackPanel { Margin = new Thickness(20) };
        var sv = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Content = sv;

        // --- stato
        root.Children.Add(Card("Stato", _info, Row(Btn("Sincronizza tutto", async () => { await Link.SyncAsync(true); Refresh(); }),
            Btn("Riconnetti", () => { Link.Reconnect(); return Task.CompletedTask; }),
            Btn("Riavvia pannello", async () => await Link.RebootAsync()))));

        // --- connessione
        foreach (var m in Enum.GetValues<ConnectionMode>())
            _mode.Items.Add(new ComboBoxItem
            {
                Tag = m,
                Content = m switch
                {
                    ConnectionMode.Auto => "Automatica (USB, poi WiFi, poi Bluetooth)",
                    ConnectionMode.Usb => "Solo USB", ConnectionMode.Wifi => "Solo WiFi", _ => "Solo Bluetooth",
                },
            });
        _mode.SelectedItem = _mode.Items.Cast<ComboBoxItem>().First(i => (ConnectionMode)i.Tag == Live.Mode);
        _port.Items.Add(new ComboBoxItem { Content = "Automatica (schede Espressif)", Tag = "" });
        foreach (var p in System.IO.Ports.SerialPort.GetPortNames().OrderBy(p => p)) _port.Items.Add(new ComboBoxItem { Content = p, Tag = p });
        _port.SelectedItem = _port.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == Live.ComPort) ?? _port.Items[0];
        _host.Text = Live.WifiHost;
        _ble.Items.Add(new ComboBoxItem { Content = Live.BleAddress == 0 ? "Il primo trovato" : $"Indirizzo {Live.BleAddress:X12}", Tag = Live.BleAddress });
        if (Live.BleAddress != 0) _ble.Items.Add(new ComboBoxItem { Content = "Il primo trovato", Tag = 0UL });
        _ble.SelectedIndex = 0;

        root.Children.Add(Card("Connessione al pannello",
            Cap("MODALITÀ"), _mode,
            Cap("PORTA USB"), _port,
            Cap("INDIRIZZO WIFI (VUOTO = RICERCA AUTOMATICA IN RETE)"), RowFill(_host, Btn("Cerca in rete", DiscoverWifi)),
            Cap("PANNELLO BLUETOOTH"), RowFill(_ble, Btn("Cerca", ScanBle)),
            Row(Btn("Applica", ApplyConnection, true))));

        // --- WiFi del pannello
        _ssid.Text = CurrentSsid();
        root.Children.Add(Card("WiFi del pannello",
            new TextBlock { Text = "Le credenziali si inviano al pannello mentre è collegato via USB o Bluetooth. Lascia vuoto il nome della rete per spegnere il WiFi.", TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["Muted"] },
            Cap("RETE (SSID)"), _ssid, Cap("PASSWORD"), _pass,
            Row(Btn("Invia al pannello", SendWifi, true))));

        // --- pannello
        _name.Text = Link.Info?.Name ?? "";
        _bleOn.IsChecked = Link.Info?.Ble ?? true;
        root.Children.Add(Card("Pannello",
            Cap("NOME (BLUETOOTH E RETE)"), _name, _bleOn,
            new TextBlock { Text = "Il pannello si riavvia per applicare nome e Bluetooth.", Foreground = (Brush)Application.Current.Resources["Muted"], FontSize = 11 },
            Row(Btn("Applica al pannello", ApplyPanel))));

        // --- firmware
        _fwInfo.TextWrapping = TextWrapping.Wrap;
        _flashLog.Visibility = Visibility.Collapsed;
        root.Children.Add(Card("Firmware",
            _fwInfo,
            Row(Btn("Scegli file...", ChooseFirmware), Btn("Aggiorna (OTA)", UpdateFirmware, true), Btn("Ripristino di fabbrica", FactoryReset)),
            Cap("RICARICA DA ZERO VIA USB (ANCHE PANNELLI CON ALTRO FIRMWARE O ALTRE PARTIZIONI)"),
            RowFill(_flashPort, Btn("Cancella e ricarica", EraseAndFlash)),
            new TextBlock
            {
                Text = "Cancella tutta la flash e scrive bootloader, partizioni e firmware con esptool. Pagine e icone vengono reinviate " +
                       "da sole; WiFi e nome del pannello vanno reimpostati.",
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
                Text = "L'integrazione aggiunge a ~/.claude/settings.json degli hook HTTP verso WinPanel (stato delle sessioni) " +
                       "e, se non ne hai già una, una status line (limiti del piano a 5 ore e settimanali, modello, contesto). " +
                       "Prima di scrivere viene salvata una copia del file.",
                TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["Muted"],
            },
            _claudeStatus,
            Opt("Notifica sul pannello quando Claude aspetta una risposta", Live.ClaudeNotify, v => Live.ClaudeNotify = v),
            Opt("Mostra la pagina Claude Code quando Claude aspetta una risposta", Live.ClaudeAutoPage, v => Live.ClaudeAutoPage = v),
            Row(Btn("Installa integrazione", () => { _msg.Text = ClaudeIntegration.Install(Live.HttpPort); RefreshClaude(); return Task.CompletedTask; }, true),
                Btn("Rimuovi", () => { _msg.Text = ClaudeIntegration.Uninstall(); RefreshClaude(); return Task.CompletedTask; }))));
        RefreshClaude();

        // --- pannello web
        _webStatus.Foreground = (Brush)Application.Current.Resources["Muted"];
        _webOn.IsChecked = Live.WebEnabled;
        _webOn.Click += async (_, _) => await ToggleWeb(_webOn.IsChecked == true);
        _webAddr.SelectionChanged += (_, _) => RefreshQr();
        _webBody.Children.Add(Cap("Indirizzo da aprire sul tablet o sul telefono (stessa rete WiFi): per nome del PC o per IP"));
        _webBody.Children.Add(_webAddr);
        _webBody.Children.Add(_webQr);
        _webBody.Children.Add(Row(
            Btn("Apri nel browser", () => { if (CurrentWebUrl() is { } u) Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); return Task.CompletedTask; }),
            Btn("Copia indirizzo", () => { if (CurrentWebUrl() is { } u) { Clipboard.SetText(u); _msg.Text = "Indirizzo copiato."; } return Task.CompletedTask; }),
            Btn("Apri porta nel firewall", async () => { _msg.Text = await FirewallRule.AddAsync(Live.WebPort); RefreshWeb(); }),
            Btn("Nuovo codice", () =>
            {
                Live.WebKey = WebPanel.NewKey();
                Live.Save();
                App.Agent.RestartWeb();
                _msg.Text = "Nuovo codice creato: i dispositivi collegati devono riaprire l'indirizzo o scansionare di nuovo il QR.";
                RefreshWeb();
                return Task.CompletedTask;
            })));
        root.Children.Add(Card("Pannello web (tablet e telefoni)",
            new TextBlock
            {
                Text = "Usa un tablet o un telefono come pannello: stesse pagine, pulsanti, stato, multimedia, notifiche e Claude. " +
                       "Si apre nel browser (anche a tutto schermo dalla schermata Home), senza installare nulla. " +
                       "L'indirizzo contiene un codice di accesso: chi non ce l'ha non può usare i pulsanti.",
                TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["Muted"],
            },
            _webOn, _webStatus, _webBody));
        App.Agent.Web.ClientsChanged += OnWebClients;
        Closed += (_, _) => App.Agent.Web.ClientsChanged -= OnWebClients;
        RefreshWeb();

        // --- opzioni dell'app
        var startWin = Opt("Avvia WinPanel con Windows", Live.StartWithWindows, v => { Live.StartWithWindows = v; App.SetStartWithWindows(v); });
        var notif = Opt("Inoltra le notifiche di Windows al pannello", Live.ForwardNotifications, v => Live.ForwardNotifications = v);
        var auto = Opt("Cambia pagina in base al programma in primo piano", Live.AutoPageSwitch, v => Live.AutoPageSwitch = v);
        var autoFw = Opt("Aggiorna da solo il firmware del pannello se è più vecchio di quello dell'app", Live.AutoUpdateFirmware,
            v => Live.AutoUpdateFirmware = v);
        root.Children.Add(Card("Applicazione", startWin, notif, auto, autoFw,
            new TextBlock
            {
                Text = $"Lettura notifiche di Windows: {App.Agent.Notifications.ListenerStatus}.\nAPI locale: http://localhost:{Live.HttpPort}/notify?title=Ciao&body=Testo  (anche POST JSON), /page?id=..., /state?id=...&on=true&sub=...",
                TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["Muted"], FontSize = 11, Margin = new Thickness(0, 6, 0, 0),
            },
            Row(Btn("Apri cartella dati", () => { Process.Start("explorer.exe", AppConfig.Folder); return Task.CompletedTask; }))));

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
            _msg.Text = "Per raggiungere il pannello web dagli altri dispositivi serve aprire la porta " + Live.WebPort +
                        " nel firewall di Windows: conferma la richiesta di amministratore.";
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
        if (!Live.WebEnabled) { _webStatus.Text = "Spento."; return; }
        if (!web.Running) { _webStatus.Text = $"Non avviato: {web.Error}"; return; }
        var n = web.ClientCount;
        var fw = await FirewallRule.ExistsAsync(Live.WebPort);
        _webStatus.Text = $"Attivo sulla porta {web.Port}.  Dispositivi collegati: " +
                          (n == 0 ? "nessuno" : $"{n} ({string.Join(", ", web.ClientAddresses.Distinct())})") +
                          (fw ? "\nFirewall di Windows: porta aperta per le reti private."
                              : "\nFirewall di Windows: porta non aperta, gli altri dispositivi potrebbero non raggiungere il PC.");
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
            _info.Text = "Pannello non collegato.\nCollegalo con il cavo USB-C: viene trovato automaticamente. Poi puoi configurare il WiFi qui sotto.";
            return;
        }
        var wifi = i.Wifi switch
        {
            "connected" => $"connesso a «{i.Ssid}», IP {i.Ip}",
            "connecting" => $"connessione a «{i.Ssid}»...",
            "failed" => $"errore di connessione a «{i.Ssid}»",
            _ => "spento",
        };
        _info.Text = $"Pannello: {i.Name}   (id {i.Id})\nFirmware: {i.Fw}\nCollegato via: {Link.Channel}\nWiFi del pannello: {wifi}\nBluetooth: {(i.Ble ? "attivo" : "spento")}";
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
        _msg.Text = "Impostazioni di connessione applicate: riconnessione in corso.";
        return Task.CompletedTask;
    }

    async Task DiscoverWifi()
    {
        _msg.Text = "Ricerca dei pannelli in rete...";
        var found = await TcpTransport.DiscoverAsync(2000);
        if (found.Count == 0) { _msg.Text = "Nessun pannello trovato in rete (il WiFi del pannello è configurato?)."; return; }
        _host.Text = found[0].Ip;
        _msg.Text = "Trovati: " + string.Join(", ", found.Select(f => $"{f.Name} ({f.Ip})"));
    }

    async Task ScanBle()
    {
        _msg.Text = "Ricerca Bluetooth (5 secondi)...";
        var found = await BleTransport.ScanAsync(5000);
        _ble.Items.Clear();
        _ble.Items.Add(new ComboBoxItem { Content = "Il primo trovato", Tag = 0UL });
        foreach (var f in found) _ble.Items.Add(new ComboBoxItem { Content = $"{f.Name}  ({f.Rssi} dBm)", Tag = f.Address });
        _ble.SelectedIndex = found.Count > 0 ? 1 : 0;
        _msg.Text = found.Count == 0 ? "Nessun pannello Bluetooth trovato." : $"{found.Count} pannelli trovati. Premi Applica per usarlo.";
    }

    async Task SendWifi()
    {
        if (!Link.IsConnected) { _msg.Text = "Collega prima il pannello (USB o Bluetooth)."; return; }
        await Link.SetWifiAsync(_ssid.Text.Trim(), _pass.Password);
        _msg.Text = _ssid.Text.Trim() == "" ? "WiFi del pannello spento." : "Credenziali inviate: il pannello si sta collegando alla rete.";
        await Task.Delay(6000);
        await Link.SendAsync(new JsonObject { ["t"] = "get_net" });
        await Task.Delay(500);
        Refresh();
    }

    async Task ApplyPanel()
    {
        if (!Link.IsConnected) { _msg.Text = "Pannello non collegato."; return; }
        var o = new JsonObject { ["ble"] = _bleOn.IsChecked == true };
        if (_name.Text.Trim() != "") o["name"] = _name.Text.Trim();
        await Link.SetPanelAsync(o);
        _msg.Text = "Impostazioni inviate (il pannello si riavvia se sono cambiati nome o Bluetooth).";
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
        foreach (var p in esp) _flashPort.Items.Add(new ComboBoxItem { Content = $"{p} (scheda Espressif)", Tag = p });
        foreach (var p in System.IO.Ports.SerialPort.GetPortNames().Where(p => !esp.Contains(p)).OrderBy(p => p))
            _flashPort.Items.Add(new ComboBoxItem { Content = p, Tag = p });
        if (_flashPort.Items.Count > 0) _flashPort.SelectedIndex = 0;
    }

    void RefreshFirmware()
    {
        var panel = Link.IsConnected ? Link.Info?.Fw ?? "?" : "non collegato";
        _fwInfo.Text = _fw == null
            ? $"Firmware del pannello: {panel}\nNessun firmware incluso nell'app: scegli un file winpanel.bin."
            : $"Firmware del pannello: {panel}\nDisponibile: {_fw.Project} {_fw.Version}, compilato il {_fw.Built:dd/MM/yyyy HH:mm}\n" +
              (_fw.IsBundled ? "(incluso nell'app)" : _fw.Path) +
              (_fw.FlashArgsDir == null ? "\n(per la ricarica da zero serve la cartella della build, con flash_args)" : "");
    }

    Task ChooseFirmware()
    {
        var d = new OpenFileDialog { Filter = "Firmware WinPanel|winpanel.bin;*.bin", Title = "Scegli il firmware (firmware/build/winpanel.bin)" };
        if (d.ShowDialog() == true)
        {
            try { _fw = FirmwareImage.Load(d.FileName); }
            catch (Exception ex) { _msg.Text = $"File non valido: {ex.Message}"; }
        }
        RefreshFirmware();
        return Task.CompletedTask;
    }

    async Task FactoryReset()
    {
        if (!Link.IsConnected) { _msg.Text = "Pannello non collegato."; return; }
        if (MessageBox.Show(this, "Cancellare dal pannello impostazioni (anche il WiFi), pagine e icone?\n" +
                "Il firmware resta; pagine e icone vengono reinviate quando si ricollega (via USB o Bluetooth).",
                "WinPanel", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        await Link.FactoryResetAsync();
        _msg.Text = "Pannello azzerato: si riavvia e riceve di nuovo pagine e icone.";
    }

    async Task EraseAndFlash()
    {
        if (_fw == null || _fw.FlashArgsDir == null) { _msg.Text = "Serve il firmware compilato (cartella firmware/build con flash_args)."; return; }
        if (_flashPort.SelectedItem is not ComboBoxItem it) { _msg.Text = "Nessuna porta COM."; return; }
        var port = (string)it.Tag;
        if (MessageBox.Show(this, $"Cancellare TUTTA la flash della scheda su {port} e caricare {_fw.Project} {_fw.Version}?\n\n" +
                "Tutto ciò che contiene (firmware, impostazioni, dati) andrà perso. Usalo solo con una scheda WT32-SC01-PLUS.",
                "WinPanel", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _flashLog.Visibility = Visibility.Visible;
        _flashLog.Clear();
        void Out(string line) => Dispatcher.BeginInvoke(() => { _flashLog.AppendText(line + Environment.NewLine); _flashLog.ScrollToEnd(); });
        await Link.SuspendAsync();   // libera la porta COM
        try
        {
            bool ok = await Flasher.EraseAndFlashAsync(port, _fw, Out);
            _msg.Text = ok ? "Firmware caricato: il pannello si riavvia e riceve pagine e icone."
                           : "Caricamento non riuscito (vedi messaggi). Se la scheda non risponde, tienila in modalità download (BOOT premuto all'accensione).";
        }
        finally { Link.Resume(); }
    }

    async Task UpdateFirmware()
    {
        if (!Link.IsConnected) { _msg.Text = "Pannello non collegato."; return; }
        if (_fw == null) { await ChooseFirmware(); if (_fw == null) return; }
        if (!_fw.Project.Equals("winpanel", StringComparison.OrdinalIgnoreCase))
        {
            _msg.Text = $"Il file è del progetto «{_fw.Project}», non WinPanel: usa la ricarica da zero.";
            return;
        }
        var cur = Link.Info?.Fw ?? "";
        var cmp = FirmwareImage.Compare(_fw.Version, cur);
        var question = cmp > 0 ? $"Aggiornare il pannello da {cur} a {_fw.Version} via {Link.Channel}?"
            : cmp == 0 ? $"Il pannello ha già la versione {cur}. Ricaricarla comunque via {Link.Channel}?"
            : $"Il file ({_fw.Version}) è PIÙ VECCHIO del firmware del pannello ({cur}). Installarlo comunque?";
        if (MessageBox.Show(this, question, "WinPanel", MessageBoxButton.YesNo,
                cmp > 0 ? MessageBoxImage.Question : MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _bar.Visibility = Visibility.Visible;
        _msg.Text = "Aggiornamento in corso: non scollegare il pannello.";
        var prog = new Progress<int>(p => { _bar.Value = p; _msg.Text = $"Aggiornamento: {p}%"; });
        try
        {
            await Link.UpdateFirmwareAsync(_fw.Data, prog);
            _msg.Text = "Firmware inviato: il pannello si riavvia con la nuova versione.";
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
