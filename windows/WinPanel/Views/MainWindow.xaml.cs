using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using WinPanel.Model;
using WinPanel.Panel;
using WinPanel.Services;

namespace WinPanel.Views;

public partial class MainWindow : Window
{
    AppConfig _cfg;
    PageDef? _page;
    int _cell = -1;
    ButtonDef? _btn;
    bool _loading, _dirty;
    readonly Dictionary<string, ImageSource?> _iconCache = new();

    static readonly string[] SwatchColors =
    {
        "", "#2563EB", "#7C3AED", "#DB2777", "#DC2626", "#EA580C", "#D97706", "#65A30D", "#059669", "#0891B2", "#475569", "#111827",
    };

    const int TopBar = 38, Margin8 = 8, Gap = 8;

    public MainWindow()
    {
        InitializeComponent();
        _cfg = Clone(App.Agent.Config);

        for (int i = 1; i <= 8; i++) ColsBox.Items.Add(i);
        for (int i = 1; i <= 6; i++) RowsBox.Items.Add(i);
        for (int i = 1; i <= 4; i++) { SpanW.Items.Add(i); SpanH.Items.Add(i); }
        foreach (var t in Themes.All) ThemeBox.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t.Id });
        foreach (var (v, l) in DimOptions) DimBox.Items.Add(new ComboBoxItem { Content = l, Tag = v });
        StateBox.ItemsSource = StateOptions.Select(s => new ComboBoxItem { Content = s.Label, Tag = s.Key }).ToList();
        BuildSwatches();
        AutoPageBox.IsChecked = App.Agent.Config.AutoPageSwitch;
        UpdateAutoPageTip();

        App.Agent.Link.StateChanged += () => Dispatcher.BeginInvoke(UpdateStatus);
        App.Agent.Link.Progress += (p, text) => Dispatcher.BeginInvoke(() => ShowProgress(p, text));
        App.Agent.ConfigChanged += () => Dispatcher.BeginInvoke(OnPanelChangedSettings);
        Closing += (s, e) =>
        {
            // la finestra si nasconde: WinPanel resta attivo nell'area di notifica
            e.Cancel = true;
            Hide();
        };

        LoadAll();
        UpdateStatus();
    }

    static AppConfig Clone(AppConfig c) => AppConfig.Import(c.Export())!;

    static readonly (int V, string L)[] DimOptions = { (0, Loc.T("Mai", "Never")), (30, "30 s"), (60, "1 min"), (120, "2 min"), (300, "5 min"), (600, "10 min") };

    static readonly (string Key, string Label)[] StateOptions =
    {
        ("", Loc.T("Nessuno", "None")), ("running", Loc.T("Programma aperto (azione Avvia)", "Program open (Launch action)")), ("mute", Loc.T("Audio muto", "Audio muted")),
        ("micmute", Loc.T("Microfono muto", "Microphone muted")), ("volume", Loc.T("Mostra il livello del volume", "Show the volume level")),
    };

    // ------------------------------------------------------------------ stato del collegamento

    void UpdateStatus()
    {
        var l = App.Agent.Link;
        var (text, brush) = l.State switch
        {
            LinkState.Connected => ($"{l.Info?.Name} · {l.Channel} · firmware {l.Info?.Fw}", "Ok"),
            LinkState.Syncing => (Loc.T($"Sincronizzazione con {l.Info?.Name}...", $"Syncing with {l.Info?.Name}..."), "Warn"),
            LinkState.Searching => (Loc.T("Ricerca del pannello (USB, WiFi, Bluetooth)...", "Looking for the panel (USB, WiFi, Bluetooth)..."), "Muted"),
            _ => (Loc.T("Pannello non collegato", "Panel not connected"), "Err"),
        };
        StatusText.Text = text;
        StatusDot.Fill = (Brush)FindResource(brush);
    }

    void ShowProgress(int p, string text)
    {
        if (p < 0) UpdateStatus();
        else StatusText.Text = text;
    }

    void OnPanelChangedSettings()
    {
        // tema o luminosita' cambiati dal pannello: si allinea l'editor
        _cfg.Theme = App.Agent.Config.Theme;
        _cfg.Brightness = App.Agent.Config.Brightness;
        _cfg.DimAfter = App.Agent.Config.DimAfter;
        _cfg.DimLevel = App.Agent.Config.DimLevel;
        LoadGlobals();
        Render();
    }

    void SetDirty(bool d = true)
    {
        _dirty = d;
        DirtyText.Text = d ? Loc.T("Modifiche non inviate", "Unsent changes") : "";
    }

    // ------------------------------------------------------------------ caricamento

    void LoadAll()
    {
        _loading = true;
        LoadGlobals();
        PagesList.ItemsSource = null;
        PagesList.ItemsSource = _cfg.Pages;
        PagesList.SelectedItem = _page != null && _cfg.Pages.Contains(_page) ? _page : _cfg.Pages.FirstOrDefault();
        _loading = false;
        LoadPage();
    }

    void LoadGlobals()
    {
        bool was = _loading;
        _loading = true;
        ThemeBox.SelectedItem = ThemeBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == _cfg.Theme) ?? ThemeBox.Items[0];
        BrightSlider.Value = _cfg.Brightness;
        BrightText.Text = $"{_cfg.Brightness}%";
        DimBox.SelectedItem = DimBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == _cfg.DimAfter) ?? DimBox.Items[3];
        _loading = was;
    }

    void LoadPage()
    {
        _page = PagesList.SelectedItem as PageDef;
        _loading = true;
        PageProps.IsEnabled = _page != null;
        if (_page != null)
        {
            PageName.Text = _page.Name;
            GridProps.Visibility = _page.Type is "grid" or "claude" ? Visibility.Visible : Visibility.Collapsed;
            RowsBox.IsEnabled = _page.Type == "grid";
            ColsBox.SelectedItem = _page.Cols;
            RowsBox.SelectedItem = _page.Rows;
            AutoApps.Text = string.Join(", ", _page.AutoApps);
            DefaultPage.IsChecked = _cfg.DefaultPageId == _page.Id;
            DisabledPage.IsChecked = _page.Disabled;
        }
        _loading = false;
        SelectCell(-1);
        Render();
    }

    void RefreshPageList()
    {
        var sel = _page;
        _loading = true;
        PagesList.ItemsSource = null;
        PagesList.ItemsSource = _cfg.Pages;
        PagesList.SelectedItem = sel;
        _loading = false;
    }

    // ------------------------------------------------------------------ anteprima del pannello

    static SolidColorBrush B(uint rgb) => new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    static SolidColorBrush B(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    static Color Darken(Color c, double f) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    static bool IsLight(Color c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 160;

    void Render()
    {
        RenderPage();
        if (_page?.Disabled == true)
        {
            var banner = new Border
            {
                Width = 480, Height = 30, Background = new SolidColorBrush(Color.FromArgb(220, 120, 30, 30)),
                Child = new TextBlock
                {
                    Text = Loc.T("Scheda disabilitata: non viene inviata al pannello", "Page disabled: it is not sent to the panel"), Foreground = Brushes.White, FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            Canvas.SetTop(banner, 290);
            Screen.Children.Add(banner);
        }
    }

    void RenderPage()
    {
        Screen.Children.Clear();
        var th = Themes.Get(_cfg.Theme);
        var bg = new LinearGradientBrush(B(th.Bg).Color, B(th.Bg2).Color, 90);
        Screen.Children.Add(new Rectangle { Width = 480, Height = 320, Fill = bg });

        // barra superiore
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new TextBlock { Text = _page?.Name ?? "", FontSize = 15, Foreground = B(th.Text), MaxWidth = 230, TextTrimming = TextTrimming.CharacterEllipsis });
        titleRow.Children.Add(new TextBlock { Text = "\uE70D", FontSize = 10, Foreground = B(th.Muted), FontFamily = IconRenderer.IconFont, Margin = new Thickness(6, 4, 0, 0) });
        Canvas.SetLeft(titleRow, 12);
        Canvas.SetTop(titleRow, 9);
        Screen.Children.Add(titleRow);
        AddText(DateTime.Now.ToString("HH:mm"), 432, 9, 15, B(th.Text));
        AddText("\uE7F8   \uE701   \uE702   \uEA8F   \uE713", 300, 12, 12, B(th.Muted), font: IconRenderer.IconFont);
        // indicatore di pagina: linea sottile in fondo alla barra (come sul pannello), solo pagine inviate
        var sent = _cfg.PanelPages.ToList();
        int idx = _page == null ? -1 : sent.IndexOf(_page);
        if (sent.Count > 1)
        {
            Screen.Children.Add(Pos(new Rectangle { Width = 480, Height = 3, Fill = B(th.Surface2) }, 0, TopBar - 3));
            if (idx >= 0)
            {
                double w = Math.Max(12, 480.0 / sent.Count);
                Screen.Children.Add(Pos(new Rectangle { Width = w, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = B(th.Primary) },
                    idx * (480 - w) / (sent.Count - 1), TopBar - 3));
            }
        }

        if (_page == null) return;
        double y0 = TopBar, areaH = 320 - TopBar;
        if (_page.Type == "claude")
        {
            RenderClaudeMock(th);
            y0 = TopBar + 200;   // come BTN_Y in firmware/main/ui_claude.c
            areaH = 320 - y0;
        }
        else if (_page.Type != "grid")
        {
            var (title, desc) = _page.Type switch
            {
                "media" => (Loc.T("Multimedia", "Media"), Loc.T("Titolo e artista del brano, play/pausa, precedente, successivo, volume, muto e microfono. Funziona con Spotify, browser e lettori di Windows.", "Song title and artist, play/pause, previous, next, volume, mute and microphone. Works with Spotify, browsers and Windows players.")),
                "stats" => (Loc.T("Stato del PC", "PC status"), Loc.T("Uso di CPU, RAM, GPU e disco, grafico CPU/RAM, velocità di rete, tempo di accensione.", "CPU, RAM, GPU and disk usage, CPU/RAM chart, network speed, uptime.")),
                "notifications" => (Loc.T("Notifiche", "Notifications"), Loc.T("Notifiche di Windows (se consentito) e quelle inviate da script con l'API locale. Tocca per eliminarle.", "Windows notifications (if allowed) and those sent by scripts through the local API. Tap to dismiss them.")),
                "clock" => (Loc.T("Orologio", "Clock"), Loc.T("Ora grande, data e brano in riproduzione o uso di CPU e RAM.", "Big time, date and the song playing or CPU and RAM usage.")),
                _ => (_page.Type, ""),
            };
            var card = new Border
            {
                Width = 440, Height = 220, CornerRadius = new CornerRadius(th.Radius), Background = B(th.Surface),
                Child = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24),
                    Children =
                    {
                        new TextBlock { Text = title, FontSize = 22, Foreground = B(th.Text), FontWeight = FontWeights.SemiBold },
                        new TextBlock { Text = desc, FontSize = 13, Foreground = B(th.Muted), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) },
                        new TextBlock { Text = Loc.T("Pagina integrata: non ha pulsanti da configurare.", "Built-in page: it has no buttons to configure."), FontSize = 11, Foreground = B(th.Primary), Margin = new Thickness(0, 14, 0, 0) },
                    },
                },
            };
            Canvas.SetLeft(card, 20);
            Canvas.SetTop(card, TopBar + 30);
            Screen.Children.Add(card);
            return;
        }

        int cols = _page.Cols, rows = _page.Type == "claude" ? 1 : _page.Rows;
        double cw = (480 - 2 * Margin8 - (cols - 1) * Gap) / (double)cols;
        double ch = (areaH - 4 - Margin8 - (rows - 1) * Gap) / (double)rows;
        var covered = new HashSet<int>();
        foreach (var b in _page.Buttons)
            for (int y = 0; y < b.H; y++)
                for (int x = 0; x < b.W; x++)
                    covered.Add(b.Pos + y * cols + x);

        for (int pos = 0; pos < cols * rows; pos++)
        {
            var b = _page.Buttons.FirstOrDefault(x => x.Pos == pos);
            if (b == null && covered.Contains(pos)) continue;
            int c = pos % cols, r = pos / cols;
            int w = b == null ? 1 : Math.Min(b.W, cols - c), h = b == null ? 1 : Math.Min(b.H, rows - r);
            var el = b == null ? EmptyCell(th, pos) : ButtonCell(th, b, cw * w + Gap * (w - 1), ch * h + Gap * (h - 1));
            el.Width = cw * w + Gap * (w - 1);
            el.Height = ch * h + Gap * (h - 1);
            Canvas.SetLeft(el, Margin8 + c * (cw + Gap));
            Canvas.SetTop(el, y0 + 4 + r * (ch + Gap));
            Screen.Children.Add(el);
        }
    }

    /// <summary>Parte alta della pagina Claude Code (dati di esempio).</summary>
    void RenderClaudeMock(PanelTheme th)
    {
        Border Card(double x, double w, UIElement child)
        {
            var c = new Border { Width = w, Height = 124, CornerRadius = new CornerRadius(th.Radius), Background = B(th.Surface), Padding = new Thickness(12), Child = child };
            Canvas.SetLeft(c, x);
            Canvas.SetTop(c, TopBar + 4);
            Screen.Children.Add(c);
            return c;
        }
        Card(8, 464, new StackPanel
        {
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Children = {
                    new Ellipse { Width = 12, Height = 12, Fill = B(th.Primary), Margin = new Thickness(0, 0, 8, 0) },
                    new TextBlock { Text = Loc.T("Al lavoro", "Working"), FontSize = 17, Foreground = B(th.Primary) } } },
                new TextBlock { Text = "WinPanel", FontSize = 14, Foreground = B(th.Text), Margin = new Thickness(0, 6, 0, 0) },
                new TextBlock { Text = Loc.T("«Aggiungi la pagina Claude»", "“Add the Claude page”"), FontSize = 12, Foreground = B(th.Muted), Margin = new Thickness(0, 4, 0, 0) },
            },
        });
        var act = new Border
        {
            Width = 464, Height = 36, CornerRadius = new CornerRadius(th.Radius), Background = B(th.Surface), Padding = new Thickness(12, 0, 12, 0),
            Child = new TextBlock { Text = Loc.T("▶  Esegue: idf.py build", "▶  Running: idf.py build"), FontSize = 13.5, Foreground = B(th.Text), VerticalAlignment = VerticalAlignment.Center },
        };
        Canvas.SetLeft(act, 8);
        Canvas.SetTop(act, TopBar + 132);
        Screen.Children.Add(act);
        AddText(Loc.T("Token oggi 1.2M  ·  ultime 5 ore 380k  ·  contesto 45%  ·  opus-5-5", "Tokens today 1.2M  ·  last 5 hours 380k  ·  context 45%  ·  opus-5-5"), 10, TopBar + 174, 11.5, B(th.Muted));
    }

    static UIElement Pos(UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        return e;
    }

    void AddText(string t, double x, double y, double size, Brush fg, double maxW = 0, FontFamily? font = null)
    {
        var tb = new TextBlock { Text = t, FontSize = size, Foreground = fg, TextTrimming = TextTrimming.CharacterEllipsis };
        if (font != null) tb.FontFamily = font;
        if (maxW > 0) tb.MaxWidth = maxW;
        Canvas.SetLeft(tb, x);
        Canvas.SetTop(tb, y);
        Screen.Children.Add(tb);
    }

    Border EmptyCell(PanelTheme th, int pos)
    {
        var bd = new Border
        {
            CornerRadius = new CornerRadius(th.Radius), BorderThickness = new Thickness(1.2),
            BorderBrush = new SolidColorBrush(Color.FromArgb(90, (byte)(th.Surface2 >> 16), (byte)(th.Surface2 >> 8), (byte)th.Surface2)),
            Background = Brushes.Transparent, Cursor = Cursors.Hand, Tag = pos, AllowDrop = true,
            Child = new TextBlock { Text = "+", FontSize = 20, Foreground = B(th.Surface2), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        if (pos == _cell) { bd.BorderBrush = B(th.Primary); bd.BorderThickness = new Thickness(2); }
        bd.MouseLeftButtonDown += Cell_MouseDown;
        bd.Drop += Cell_Drop;
        return bd;
    }

    Border ButtonCell(PanelTheme th, ButtonDef b, double w, double h)
    {
        Color baseCol = string.IsNullOrEmpty(b.Color) ? B(th.Surface).Color : B(b.Color).Color;
        bool colored = !string.IsNullOrEmpty(b.Color);
        Brush fg = colored ? (IsLight(baseCol) ? B(0x111111) : Brushes.White) : B(th.Text);
        Brush iconFg = colored ? fg : B(th.Primary);
        Brush bg = th.Grad ? new LinearGradientBrush(baseCol, Darken(baseCol, 0.84), 90) : new SolidColorBrush(baseCol);

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var icon = IconElement(b.Icon, iconFg, Math.Min(48, h - (string.IsNullOrEmpty(b.Label) ? 8 : 26)));
        if (icon != null) stack.Children.Add(icon);
        if (!string.IsNullOrEmpty(b.Label) || icon == null)
            stack.Children.Add(new TextBlock
            {
                Text = b.Label, Foreground = fg, FontSize = icon == null ? 16 : (h < 80 || w < 130 ? 11.5 : 13),
                TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = w - 8,
                TextWrapping = icon == null ? TextWrapping.Wrap : TextWrapping.NoWrap, Margin = new Thickness(0, 4, 0, 0),
            });
        var grid = new Grid();
        grid.Children.Add(stack);
        if (b.StateSource != "")
            grid.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = B(th.Ok), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(5), Opacity = 0.7, ToolTip = Loc.T("Indicatore di stato", "Status indicator") });
        if (b.Local != "")
            grid.Children.Add(new TextBlock { Text = "\uE7F4", FontFamily = IconRenderer.IconFont, FontSize = 9, Foreground = fg, Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(5), ToolTip = "Azione sul pannello" });

        var bd = new Border
        {
            CornerRadius = new CornerRadius(th.Radius), Background = bg, Child = grid, Cursor = Cursors.Hand, Tag = b.Pos, AllowDrop = true,
            BorderThickness = new Thickness(th.Border), BorderBrush = th.Border > 0 ? new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)) : null,
            ToolTip = b.Local != "" ? Loc.T($"Pannello: {b.Local}", $"Panel: {b.Local}") : b.Action.Summary,
        };
        if (b.Pos == _cell)
        {
            bd.BorderBrush = B(th.Primary);
            bd.BorderThickness = new Thickness(2.5);
        }
        bd.MouseLeftButtonDown += Cell_MouseDown;
        bd.MouseMove += Cell_MouseMove;
        bd.Drop += Cell_Drop;
        return bd;
    }

    FrameworkElement? IconElement(IconRef ic, Brush tint, double size)
    {
        if (size < 14) size = 14;
        if (ic.Kind == IconKind.Symbol)
            return new TextBlock { Text = "\u25CF", Foreground = tint, FontSize = size * 0.5, HorizontalAlignment = HorizontalAlignment.Center };
        var key = ic.Key;
        if (key == "") return null;
        if (!_iconCache.TryGetValue(key, out var img)) _iconCache[key] = img = IconRenderer.Preview(ic);
        if (img == null) return null;
        if (ic.Kind == IconKind.Glyph || !ic.FullColor)
            return new Rectangle { Width = size, Height = size, Fill = tint, OpacityMask = new ImageBrush(img), HorizontalAlignment = HorizontalAlignment.Center };
        return new Image { Source = img, Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
    }

    // ------------------------------------------------------------------ selezione e trascinamento

    Point _downAt;

    void Cell_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _downAt = e.GetPosition(Screen);
        SelectCell((int)((FrameworkElement)sender).Tag);
        Render();
    }

    void Cell_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _btn == null) return;
        var p = e.GetPosition(Screen);
        if (Math.Abs(p.X - _downAt.X) < 6 && Math.Abs(p.Y - _downAt.Y) < 6) return;
        DragDrop.DoDragDrop((DependencyObject)sender, _btn.Id, DragDropEffects.Move);
    }

    void Cell_Drop(object sender, DragEventArgs e)
    {
        if (_page == null || e.Data.GetData(typeof(string)) is not string id) return;
        var src = _page.Buttons.FirstOrDefault(b => b.Id == id);
        int target = (int)((FrameworkElement)sender).Tag;
        if (src == null || src.Pos == target) return;
        var other = _page.Buttons.FirstOrDefault(b => b.Pos == target);
        if (other != null) other.Pos = src.Pos;   // scambio
        src.Pos = target;
        SetDirty();
        SelectCell(target);
        Render();
    }

    void SelectCell(int pos)
    {
        _cell = pos;
        _btn = _page?.Buttons.FirstOrDefault(b => b.Pos == pos);
        LoadButton();
    }

    // ------------------------------------------------------------------ proprieta' del pulsante

    void LoadButton()
    {
        _loading = true;
        bool cell = _page?.Type is "grid" or "claude" && _cell >= 0;
        NoSelection.Visibility = cell ? Visibility.Collapsed : Visibility.Visible;
        BtnEditor.Visibility = cell ? Visibility.Visible : Visibility.Collapsed;
        if (!cell) { _loading = false; return; }

        var b = _btn ?? new ButtonDef();
        PropsTitle.Text = _btn == null ? Loc.T($"Nuovo pulsante (cella {_cell + 1})", $"New button (cell {_cell + 1})") : Loc.T($"Pulsante «{b.Label}»", $"Button “{b.Label}”");
        BtnLabel.Text = b.Label;
        BtnIconPreview.Source = b.Icon.Key == "" ? null : (_iconCache.TryGetValue(b.Icon.Key, out var im) ? im : IconRenderer.Preview(b.Icon));
        FullColor.Visibility = b.Icon.Kind == IconKind.File ? Visibility.Visible : Visibility.Collapsed;
        FullColor.IsChecked = b.Icon.FullColor;
        SpanW.SelectedItem = b.W;
        SpanH.SelectedItem = b.H;
        foreach (var s in Swatches.Children.OfType<Border>())
            s.BorderBrush = (string)s.Tag == b.Color ? Brushes.White : Brushes.Transparent;

        LocalBox.Items.Clear();
        LocalBox.Items.Add(new ComboBoxItem { Content = Loc.T("Nessuna (esegue l'azione sul PC)", "None (runs the action on the PC)"), Tag = "" });
        foreach (var (k, l) in new[] { ("page_next", Loc.T("Pagina successiva", "Next page")), ("page_prev", Loc.T("Pagina precedente", "Previous page")), ("brightness_up", Loc.T("Luminosità +", "Brightness +")),
                     ("brightness_down", Loc.T("Luminosità -", "Brightness -")), ("theme_next", Loc.T("Tema successivo", "Next theme")), ("settings", Loc.T("Impostazioni del pannello", "Panel settings")), ("saver", Loc.T("Salvaschermo", "Screen saver")) })
            LocalBox.Items.Add(new ComboBoxItem { Content = l, Tag = k });
        foreach (var p in _cfg.Pages)
            LocalBox.Items.Add(new ComboBoxItem { Content = Loc.T($"Vai alla pagina «{p.Name}»", $"Go to page “{p.Name}”"), Tag = "page:" + p.Id });
        LocalBox.SelectedItem = LocalBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == b.Local) ?? LocalBox.Items[0];
        PcActions.Visibility = b.Local == "" ? Visibility.Visible : Visibility.Collapsed;

        var ae = new ActionEditor(b.Action);
        ae.Changed += () => { EnsureButton(); Touch(); };
        ae.FileChosen += OnFileChosen;
        ActionHost.Content = ae;
        var le = new ActionEditor(b.LongAction);
        le.Changed += () => { EnsureButton(); Touch(); };
        LongActionHost.Content = le;
        StateBox.SelectedItem = StateBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == b.StateSource);
        if (_btn == null) _pending = b;
        _loading = false;
    }

    ButtonDef? _pending;   // pulsante in creazione (cella vuota), aggiunto alla prima modifica

    ButtonDef EnsureButton()
    {
        if (_btn != null) return _btn;
        var b = _pending ?? new ButtonDef();
        b.Pos = _cell;
        _page!.Buttons.Add(b);
        _btn = b;
        _pending = null;
        PropsTitle.Text = Loc.T($"Pulsante «{b.Label}»", $"Button “{b.Label}”");
        return b;
    }

    void Touch()
    {
        SetDirty();
        Render();
    }

    void OnFileChosen(string path)
    {
        var b = EnsureButton();
        if (b.Icon.Kind == IconKind.None || b.Icon.Kind == IconKind.File)
        {
            b.Icon = new IconRef { Kind = IconKind.File, Path = path, FullColor = true };
            _iconCache.Remove(b.Icon.Key);
        }
        if (string.IsNullOrWhiteSpace(b.Label)) b.Label = System.IO.Path.GetFileNameWithoutExtension(path);
        if (b.Action.Type == ActionType.Launch && b.StateSource == "") b.StateSource = "running";
        var keep = _cell;
        SelectCell(keep);
        Touch();
    }

    void BtnLabel_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        EnsureButton().Label = BtnLabel.Text;
        Touch();
    }

    void PickGlyph_Click(object sender, RoutedEventArgs e)
    {
        var d = new IconPicker { Owner = this };
        if (d.ShowDialog() != true || d.Selected == null) return;
        var b = EnsureButton();
        b.Icon = new IconRef { Kind = IconKind.Glyph, Glyph = d.Selected };
        if (string.IsNullOrWhiteSpace(b.Label) && d.SelectedName != null) b.Label = d.SelectedName;
        SelectCell(_cell);
        Touch();
    }

    void PickFile_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog
        {
            Filter = "Immagini, programmi e collegamenti|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico;*.exe;*.lnk;*.dll|Tutti i file|*.*",
            DereferenceLinks = false,
        };
        if (d.ShowDialog() != true) return;
        var b = EnsureButton();
        b.Icon = new IconRef { Kind = IconKind.File, Path = d.FileName, FullColor = true };
        _iconCache.Remove(b.Icon.Key);
        SelectCell(_cell);
        Touch();
    }

    void NoIcon_Click(object sender, RoutedEventArgs e)
    {
        EnsureButton().Icon = new IconRef();
        SelectCell(_cell);
        Touch();
    }

    void FullColor_Click(object sender, RoutedEventArgs e)
    {
        var b = EnsureButton();
        b.Icon.FullColor = FullColor.IsChecked == true;
        SelectCell(_cell);
        Touch();
    }

    void BuildSwatches()
    {
        foreach (var c in SwatchColors)
        {
            var sw = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 6, 6),
                BorderThickness = new Thickness(2), Cursor = Cursors.Hand, Tag = c,
                Background = c == "" ? (Brush)FindResource("Panel2") : B(c),
                ToolTip = c == "" ? Loc.T("Colore del tema", "Theme color") : c,
                Child = c == "" ? new TextBlock { Text = "T", FontSize = 11, Foreground = (Brush)FindResource("Muted"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null,
            };
            sw.MouseLeftButtonDown += (s, e) =>
            {
                EnsureButton().Color = (string)((Border)s!).Tag;
                SelectCell(_cell);
                Touch();
            };
            Swatches.Children.Add(sw);
        }
        var custom = new Button { Content = Loc.T("Altro...", "More..."), Padding = new Thickness(8, 2, 8, 2), Height = 24, VerticalAlignment = VerticalAlignment.Top };
        custom.Click += (_, _) =>
        {
            using var cd = new System.Windows.Forms.ColorDialog { FullOpen = true };
            if (cd.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            EnsureButton().Color = $"#{cd.Color.R:X2}{cd.Color.G:X2}{cd.Color.B:X2}";
            SelectCell(_cell);
            Touch();
        };
        Swatches.Children.Add(custom);
    }

    void Span_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || SpanW.SelectedItem == null || SpanH.SelectedItem == null) return;
        var b = EnsureButton();
        b.W = (int)SpanW.SelectedItem;
        b.H = (int)SpanH.SelectedItem;
        Touch();
    }

    void LocalBox_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LocalBox.SelectedItem is not ComboBoxItem it) return;
        EnsureButton().Local = (string)it.Tag;
        PcActions.Visibility = (string)it.Tag == "" ? Visibility.Visible : Visibility.Collapsed;
        Touch();
    }

    void StateBox_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || StateBox.SelectedItem is not ComboBoxItem it) return;
        EnsureButton().StateSource = (string)it.Tag;
        Touch();
    }

    void Test_Click(object sender, RoutedEventArgs e)
    {
        var b = _btn ?? _pending;
        if (b == null) return;
        if (b.Local != "")
        {
            MessageBox.Show(this, Loc.T("Questo pulsante agisce sul pannello: si prova toccandolo sul pannello.", "This button acts on the panel: try it by tapping it on the panel."), "WinPanel");
            return;
        }
        // si lascia il tempo di tornare alla finestra giusta per le scorciatoie
        if (b.Action.Type is ActionType.Hotkey or ActionType.Text or ActionType.Clipboard or ActionType.Window or ActionType.Macro)
        {
            WindowState = WindowState.Minimized;
            _ = System.Threading.Tasks.Task.Delay(800).ContinueWith(_ => App.Agent.RunActionAsync(b.Action));
        }
        else _ = App.Agent.RunActionAsync(b.Action);
    }

    void BtnDup_Click(object sender, RoutedEventArgs e)
    {
        if (_btn == null || _page == null) return;
        var used = _page.Buttons.SelectMany(b => Enumerable.Range(0, b.H).SelectMany(y => Enumerable.Range(0, b.W).Select(x => b.Pos + y * _page.Cols + x))).ToHashSet();
        int free = Enumerable.Range(0, _page.Cols * _page.Rows).FirstOrDefault(p => !used.Contains(p), -1);
        if (free < 0) { MessageBox.Show(this, Loc.T("Non ci sono celle libere in questa pagina.", "There are no free cells on this page."), "WinPanel"); return; }
        var c = _btn.Clone();
        c.Id = Util.NewId("b");
        c.Pos = free;
        c.W = c.H = 1;
        _page.Buttons.Add(c);
        SelectCell(free);
        Touch();
    }

    void BtnDel_Click(object sender, RoutedEventArgs e)
    {
        if (_btn == null || _page == null) return;
        _page.Buttons.Remove(_btn);
        SelectCell(_cell);
        Touch();
    }

    // ------------------------------------------------------------------ pagine

    void PagesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        LoadPage();
        // il pannello mostra la stessa pagina (se e' gia' stata inviata)
        if (_page != null && App.Agent.Config.PanelPages.Any(p => p.Id == _page.Id))
            _ = App.Agent.ShowPageAsync(_page.Id);
    }

    void AddPage_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (var (type, label) in new[] { ("grid", Loc.T("Pagina di pulsanti", "Button page")), ("media", Loc.T("Multimedia", "Media")), ("stats", Loc.T("Stato del PC", "PC status")),
                     ("notifications", Loc.T("Notifiche", "Notifications")), ("clock", Loc.T("Orologio", "Clock")), ("claude", "Claude") })
        {
            var mi = new MenuItem { Header = label };
            mi.Click += (_, _) =>
            {
                var p = type == "claude" ? Defaults.ClaudePage()
                    : new PageDef { Type = type, Name = type == "grid" ? Loc.T($"Pagina {_cfg.Pages.Count + 1}", $"Page {_cfg.Pages.Count + 1}") : label };
                if (type != "grid") p.Id = type + "_" + Util.NewId("");
                _cfg.Pages.Add(p);
                _page = p;
                LoadAll();
                SetDirty();
            };
            menu.Items.Add(mi);
        }
        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
    }

    void MovePage(int d)
    {
        if (_page == null) return;
        int i = _cfg.Pages.IndexOf(_page), j = i + d;
        if (j < 0 || j >= _cfg.Pages.Count) return;
        _cfg.Pages.RemoveAt(i);
        _cfg.Pages.Insert(j, _page);
        LoadAll();
        SetDirty();
    }

    void PageUp_Click(object sender, RoutedEventArgs e) => MovePage(-1);
    void PageDown_Click(object sender, RoutedEventArgs e) => MovePage(1);

    void PageDup_Click(object sender, RoutedEventArgs e)
    {
        if (_page == null) return;
        var json = System.Text.Json.JsonSerializer.Serialize(_page);
        var p = System.Text.Json.JsonSerializer.Deserialize<PageDef>(json)!;
        p.Id = Util.NewId("p");
        p.Name += Loc.T(" (copia)", " (copy)");
        foreach (var b in p.Buttons) b.Id = Util.NewId("b");
        _cfg.Pages.Insert(_cfg.Pages.IndexOf(_page) + 1, p);
        _page = p;
        LoadAll();
        SetDirty();
    }

    void PageDel_Click(object sender, RoutedEventArgs e)
    {
        if (_page == null || _cfg.Pages.Count <= 1) return;
        if (MessageBox.Show(this, Loc.T($"Eliminare la pagina «{_page.Name}»?", $"Delete the page “{_page.Name}”?"), "WinPanel", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _cfg.Pages.Remove(_page);
        _page = null;
        LoadAll();
        SetDirty();
    }

    void PageName_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading || _page == null) return;
        _page.Name = PageName.Text;
        RefreshPageList();
        Touch();
    }

    void GridSize_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _page == null || ColsBox.SelectedItem == null || RowsBox.SelectedItem == null) return;
        int nc = (int)ColsBox.SelectedItem, nr = (int)RowsBox.SelectedItem;
        // si mantengono riga e colonna dei pulsanti; quelli che escono dalla griglia vengono eliminati
        var lost = _page.Buttons.Where(b => b.Pos % _page.Cols >= nc || b.Pos / _page.Cols >= nr).ToList();
        if (lost.Count > 0 && MessageBox.Show(this, Loc.T($"{lost.Count} pulsanti escono dalla griglia e verranno eliminati. Continuare?", $"{lost.Count} buttons fall outside the grid and will be deleted. Continue?"),
                "WinPanel", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            _loading = true;
            ColsBox.SelectedItem = _page.Cols;
            RowsBox.SelectedItem = _page.Rows;
            _loading = false;
            return;
        }
        foreach (var b in lost) _page.Buttons.Remove(b);
        foreach (var b in _page.Buttons) b.Pos = b.Pos / _page.Cols * nc + b.Pos % _page.Cols;
        _page.Cols = nc;
        _page.Rows = nr;
        RefreshPageList();
        SelectCell(-1);
        Touch();
    }

    void AutoApps_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading || _page == null) return;
        _page.AutoApps = AutoApps.Text.Split(',', ';').Select(s => s.Trim())
            .Select(s => s.StartsWith("title:", StringComparison.OrdinalIgnoreCase) ? s : s.Replace(".exe", "", StringComparison.OrdinalIgnoreCase))
            .Where(s => s.Length > 0).ToList();
        SetDirty();
    }

    void DisabledPage_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || _page == null) return;
        _page.Disabled = DisabledPage.IsChecked == true;
        RefreshPageList();
        Touch();
    }

    void DefaultPage_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || _page == null) return;
        _cfg.DefaultPageId = DefaultPage.IsChecked == true ? _page.Id : (_cfg.DefaultPageId == _page.Id ? "" : _cfg.DefaultPageId);
        SetDirty();
    }

    // ------------------------------------------------------------------ impostazioni globali

    void ThemeBox_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeBox.SelectedItem is not ComboBoxItem it) return;
        _cfg.Theme = (string)it.Tag;
        Touch();
    }

    void Bright_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (BrightText == null) return;
        BrightText.Text = $"{(int)BrightSlider.Value}%";
        if (_loading) return;
        _cfg.Brightness = (int)BrightSlider.Value;
        // la luminosita' si applica subito, senza attendere il salvataggio
        App.Agent.Config.Brightness = _cfg.Brightness;
        _ = App.Agent.Link.SendSettingsAsync(App.Agent.Config);
        SetDirty();
    }

    void Dim_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || DimBox.SelectedItem is not ComboBoxItem it) return;
        _cfg.DimAfter = (int)it.Tag;
        SetDirty();
    }

    // ------------------------------------------------------------------ comandi

    async void Save_Click(object sender, RoutedEventArgs e)
    {
        SaveBtn.IsEnabled = false;
        try
        {
            await App.Agent.ApplyConfigAsync(Clone(_cfg));
            SetDirty(false);
            if (!App.Agent.Link.IsConnected)
                DirtyText.Text = Loc.T("Salvato (verrà inviato quando il pannello si collega)", "Saved (it will be sent when the panel connects)");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "WinPanel", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally { SaveBtn.IsEnabled = true; }
    }

    /// <summary>Si applica subito (non serve "Salva"): e' un'impostazione dell'app, non delle pagine.</summary>
    void AutoPage_Click(object sender, RoutedEventArgs e)
    {
        bool on = AutoPageBox.IsChecked == true;
        UpdateAutoPageTip();
        if (App.Agent.Config.AutoPageSwitch == on) return;
        App.Agent.Config.AutoPageSwitch = on;
        _cfg.AutoPageSwitch = on;
        App.Agent.Config.Save();
    }

    void UpdateAutoPageTip() => AutoPageBox.ToolTip = AutoPageBox.IsChecked == true
        ? Loc.T("Cambio pagina automatico: attivo (il pannello mostra la pagina del programma in primo piano)", "Automatic page switch: on (the panel shows the page of the program in the foreground)")
        : Loc.T("Cambio pagina automatico: spento", "Automatic page switch: off");

    void Device_Click(object sender, RoutedEventArgs e)
    {
        var d = new DeviceWindow(_cfg) { Owner = this };
        d.ShowDialog();
        AutoPageBox.IsChecked = App.Agent.Config.AutoPageSwitch;
        if (d.ConfigChanged) SetDirty();
    }

    void Log_Click(object sender, RoutedEventArgs e) => new LogWindow { Owner = this }.Show();

    void Exit_Click(object sender, RoutedEventArgs e)
    {
        if (_dirty && MessageBox.Show(this, Loc.T("Ci sono modifiche non inviate. Uscire comunque?", "There are unsent changes. Exit anyway?"), "WinPanel",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        ((App)Application.Current).ExitApp();
    }

    void ImportExport_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        var exp = new MenuItem { Header = Loc.T("Esporta configurazione...", "Export configuration...") };
        exp.Click += (_, _) =>
        {
            var d = new SaveFileDialog { Filter = Loc.T("Configurazione WinPanel|*.json", "WinPanel configuration|*.json"), FileName = "winpanel.json" };
            if (d.ShowDialog() == true) File.WriteAllText(d.FileName, _cfg.Export());
        };
        var imp = new MenuItem { Header = Loc.T("Importa configurazione...", "Import configuration...") };
        imp.Click += (_, _) =>
        {
            var d = new OpenFileDialog { Filter = Loc.T("Configurazione WinPanel|*.json", "WinPanel configuration|*.json") };
            if (d.ShowDialog() != true) return;
            try
            {
                var c = AppConfig.Import(File.ReadAllText(d.FileName)) ?? throw new Exception(Loc.T("file vuoto", "empty file"));
                _cfg = c;
                _page = null;
                _iconCache.Clear();
                LoadAll();
                SetDirty();
            }
            catch (Exception ex) { MessageBox.Show(this, Loc.T($"File non valido: {ex.Message}", $"Invalid file: {ex.Message}"), "WinPanel"); }
        };
        var reset = new MenuItem { Header = Loc.T("Ripristina le pagine predefinite", "Restore the default pages") };
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show(this, Loc.T("Sostituire tutte le pagine con quelle predefinite?", "Replace all pages with the default ones?"), "WinPanel", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            var d = Defaults.Create();
            _cfg.Pages = d.Pages;
            _cfg.DefaultPageId = d.DefaultPageId;
            _page = null;
            LoadAll();
            SetDirty();
        };
        menu.Items.Add(exp);
        menu.Items.Add(imp);
        menu.Items.Add(new Separator());
        menu.Items.Add(reset);
        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
    }
}
