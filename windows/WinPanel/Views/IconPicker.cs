using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using WinPanel.Model;
using WinPanel.Services;

namespace WinPanel.Views;

/// <summary>Scelta di un glifo dal font di icone di Windows (Segoe Fluent Icons / MDL2 Assets).</summary>
public sealed class IconPicker : Window
{
    public string? Selected { get; private set; }
    public string? SelectedName { get; private set; }

    /// <summary>Voce del catalogo: nome nella lingua in uso; la ricerca trova sia il nome italiano sia quello inglese.</summary>
    static (string Hex, string Name, string Tags) N(string hex, string it, string en, string tags) =>
        (hex, Loc.T(it, en), $"{it} {en} {tags}".ToLowerInvariant());

    /// <summary>Glifi con nome (per la ricerca); "Tutti" mostra l'intero font.</summary>
    static readonly (string Hex, string Name, string Tags)[] Named =
    {
        N("E8C8", "Copia", "Copy", "copy"), N("E8C6", "Taglia", "Cut", "cut"), N("E77F", "Incolla", "Paste", "paste appunti"), N("E7A7", "Annulla", "Undo", "undo"),
        N("E7A6", "Ripeti", "Redo", "redo"), N("E8B3", "Seleziona", "Select all", "select all"), N("E74E", "Salva", "Save", "save"), N("E721", "Cerca", "Search", "search find"),
        N("E749", "Stampa", "Print", "print"), N("E74D", "Elimina", "Delete", "delete cestino trash cestino"), N("E710", "Aggiungi", "Add", "add plus piu"),
        N("E738", "Rimuovi", "Remove", "minus meno"), N("E70F", "Modifica", "Edit", "edit pencil matita"), N("E8E5", "Apri file", "Open file", "open"), N("E8A5", "Documento", "Document", "document file"),
        N("E8B7", "Cartella", "Folder", "folder explorer esplora"), N("E8F1", "Libreria", "Library", "library"), N("E896", "Download", "Download", "download"),
        N("E898", "Upload", "Upload", "upload"), N("E895", "Sincronizza", "Sync", "sync"), N("E72C", "Aggiorna", "Refresh", "refresh reload"), N("E72D", "Condividi", "Share", "share"),
        N("E71B", "Link", "Link", "link"), N("E753", "Cloud", "Cloud", "cloud"), N("E774", "Web", "Web", "globe browser internet internet"), N("E909", "Mondo", "World", "world"),
        N("E715", "Posta", "Mail", "mail email email"), N("E8BD", "Messaggio", "Message", "chat message"), N("E717", "Telefono", "Phone", "phone call"),
        N("E77B", "Contatto", "Contact", "contact person"), N("E716", "Persone", "People", "people team"), N("E787", "Calendario", "Calendar", "calendar"),
        N("E823", "Orologio", "Clock", "clock time"), N("E7ED", "Sveglia", "Alarm", "alarm"), N("E916", "Cronometro", "Stopwatch", "stopwatch timer"),
        N("E713", "Impostazioni", "Settings", "settings gear ingranaggio"), N("E80F", "Home", "Home", "home casa casa"), N("E72E", "Blocca", "Lock", "lock"), N("E785", "Sblocca", "Unlock", "unlock"),
        N("E7E8", "Spegni", "Shut down", "power shutdown arresta"), N("E708", "Sospendi", "Sleep", "sleep moon luna"), N("E777", "Riavvia", "Restart", "restart"),
        N("E7F4", "Desktop", "Desktop", "monitor desktop tv"), N("E7F8", "PC", "PC", "computer device"), N("E7C4", "Finestre", "Windows", "task view"),
        N("E737", "Schermo intero", "Full screen", "fullscreen"), N("E740", "Ingrandisci", "Maximize", "maximize"), N("E921", "Riduci", "Minimize", "minimize"),
        N("E8BB", "Chiudi", "Close", "close x"), N("E711", "Annulla x", "Cancel", "cancel x"), N("E8FB", "OK", "OK", "accept check"), N("E90C", "A sinistra", "Snap left", "dock left snap"),
        N("E90D", "A destra", "Snap right", "dock right snap"), N("E722", "Fotocamera", "Camera", "camera screenshot screenshot cattura"), N("E91B", "Foto", "Photo", "photo image"),
        N("E714", "Video", "Video", "video"), N("E8B8", "Webcam", "Webcam", "webcam"), N("E8D6", "Musica", "Music", "music audio audio"), N("E768", "Play", "Play", "play"),
        N("E769", "Pausa", "Pause", "pause"), N("E71A", "Stop", "Stop", "stop"), N("E893", "Successivo", "Next", "next skip"), N("E892", "Precedente", "Previous", "previous back"),
        N("E8B1", "Casuale", "Shuffle", "shuffle"), N("E8EE", "Ripeti tutto", "Repeat all", "repeat"), N("E767", "Volume", "Volume", "volume speaker"),
        N("E995", "Volume +", "Volume +", "volume up"), N("E993", "Volume -", "Volume -", "volume down"), N("E74F", "Muto", "Mute", "mute"),
        N("E720", "Microfono", "Microphone", "mic microphone"), N("EC54", "Mic spento", "Mic off", "mic off"), N("E7F6", "Cuffie", "Headphones", "headphones"),
        N("E7F5", "Altoparlanti", "Speakers", "speakers"), N("E706", "Luminosità", "Brightness", "brightness sun"), N("E701", "WiFi", "WiFi", "wifi"),
        N("E702", "Bluetooth", "Bluetooth", "bluetooth"), N("E839", "Rete", "Network", "ethernet network"), N("E83F", "Batteria", "Battery", "battery"),
        N("E765", "Tastiera", "Keyboard", "keyboard"), N("E962", "Mouse", "Mouse", "mouse"), N("E76E", "Emoji", "Emoji", "emoji smile"), N("E8C1", "Traduci", "Translate", "translate"),
        N("E8D2", "Carattere", "Font", "font"), N("E8DD", "Grassetto", "Bold", "bold"), N("E8DB", "Corsivo", "Italic", "italic"), N("E8DC", "Sottolineato", "Underline", "underline"),
        N("E8E4", "Allinea", "Align", "align left"), N("E8FD", "Elenco", "List", "list bullets"), N("E7A8", "Ritaglia", "Crop", "crop"), N("E790", "Colore", "Color", "color paint"),
        N("EDC6", "Penna", "Pen", "pen ink"), N("E943", "Codice", "Code", "code developer"), N("E756", "Terminale", "Terminal", "command prompt cmd console"),
        N("EBE8", "Bug", "Bug", "debug"), N("E90F", "Strumenti", "Tools", "repair tools sviluppatore"), N("E9D9", "Diagnostica", "Diagnostics", "diagnostic task manager"),
        N("E9F5", "Processore", "Processor", "cpu processing"), N("EA18", "Scudo", "Shield", "shield security"), N("E8EF", "Calcolatrice", "Calculator", "calculator"),
        N("E7FC", "Giochi", "Games", "game controller"), N("E990", "Xbox", "Xbox", "xbox"), N("E719", "Negozio", "Store", "shop store"), N("E734", "Preferito", "Favorite", "star favorite"),
        N("EB51", "Cuore", "Heart", "heart love"), N("E718", "Fissa", "Pin", "pin"), N("E7C1", "Bandiera", "Flag", "flag"), N("E8EC", "Etichetta", "Tag", "tag"),
        N("E71C", "Filtro", "Filter", "filter"), N("E8CB", "Ordina", "Sort", "sort"), N("EA80", "Lampadina", "Light bulb", "lightbulb idea"), N("E754", "Torcia", "Flashlight", "flashlight"),
        N("E7BA", "Avviso", "Warning", "warning"), N("E946", "Info", "Info", "info"), N("E897", "Aiuto", "Help", "help question"), N("EA8F", "Notifiche", "Notifications", "bell notification"),
        N("E707", "Posizione", "Location", "map pin location"), N("E804", "Auto", "Car", "car"), N("E709", "Aereo", "Airplane", "airplane"), N("E80A", "Stampante 3D", "3D printer", "3d"),
        N("E72B", "Indietro", "Back", "back arrow left"), N("E72A", "Avanti", "Forward", "forward arrow right"), N("E74A", "Su", "Up", "up arrow"),
        N("E74B", "Giù", "Down", "down arrow"), N("E76B", "Sinistra", "Left", "chevron left"), N("E76C", "Destra", "Right", "chevron right"),
        N("E8A3", "Zoom +", "Zoom +", "zoom in"), N("E71F", "Zoom -", "Zoom -", "zoom out"), N("E712", "Altro", "More", "more dots puntini"), N("E700", "Menu", "Menu", "hamburger menu"),
        N("E8A4", "Segnalibri", "Bookmarks", "bookmarks"), N("E7C3", "Pagina", "Page", "page"), N("E8F4", "Nuova cartella", "New folder", "new folder"),
        N("E8F2", "Chat", "Chat", "chat"), N("E8F3", "Sposta", "Move", "move"), N("E81C", "Cronologia", "History", "history"), N("E7EF", "Lampo", "Flash", "flash"),
        N("E781", "Contatore", "Counter", "counter"), N("E8AB", "Cambia", "Switch", "switch"), N("E8E1", "Mi piace", "Like", "like thumbs up"),
        N("E8E0", "Non mi piace", "Dislike", "dislike"), N("E7E6", "Gioco", "Puzzle", "puzzle puzzle"), N("E8B9", "Allegato", "Attachment", "attach clip graffetta"),
        N("E81E", "Mappa", "Map", "map"), N("F003", "Ramo", "Branch", "branch git fork git"), N("E7C8", "Punto", "Dot", "breakpoint record dot registra"),
        N("EA86", "Estensione", "Extension", "puzzle extension plugin"), N("EC7A", "Strumenti", "Tools", "developer tools devtools sviluppatore"),
        N("E90A", "Commento", "Comment", "comment"), N("E8AC", "Rinomina", "Rename", "rename"), N("E8A7", "Apri in", "Open in", "open new go"),
        N("E895", "Sincronizza", "Sync", "rebuild sync refresh"), N("E945", "Fulmine", "Lightning", "lightning hot reload fast veloce"),
        N("E8B0", "Cursore", "Cursor", "cursor pointer"),
        N("E78C", "Salva tutto", "Save all", "save all"),
        N("E7E6", "Evidenziatore", "Highlighter", "highlight marker"), N("E75C", "Gomma", "Eraser", "eraser clear"), N("E790", "Tavolozza", "Palette", "palette color format"),
        N("E8E3", "Centra", "Center", "align center"), N("E8E2", "Allinea a destra", "Align right", "align right"), N("EA40", "Elenco numerato", "Numbered list", "numbering list"),
        N("E1D0", "Calcolatrice", "Calculator", "sum calculator"), N("E825", "Banca", "Bank", "bank money accounting soldi contabilita"), N("EB05", "Torta", "Pie chart", "pie chart percent grafico percentuale"),
        N("E80A", "Tabella", "Table", "table grid griglia"),
        N("E8CA", "Rispondi", "Reply", "reply mail"), N("E8C2", "Rispondi a tutti", "Reply all", "reply all"), N("E89C", "Inoltra", "Forward", "forward mail"),
        N("E724", "Invia", "Send", "send paper plane"), N("E163", "Appuntamento", "Appointment", "calendar event"), N("E7FB", "Rettangolo", "Rectangle", "merge box"), N("EA37", "Righe", "Lines", "lines list goto vai a riga"), N("E9F3", "Ricarica", "Reload", "reload"), N("E80D", "Spina", "Plug", "plug"), N("EB50", "Casco", "Headset", "headset"),
    };

    readonly WrapPanel _grid = new();
    readonly TextBox _search = new();
    readonly ToggleButton _all = new() { Content = Loc.T("Tutti i glifi", "All glyphs") };

    public IconPicker()
    {
        Title = Loc.T("Scegli un'icona", "Choose an icon");
        Width = 760;
        Height = 620;
        Background = (Brush)Application.Current.Resources["Bg"];
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResizeWithGrip;

        var top = new DockPanel { Margin = new Thickness(14, 14, 14, 8) };
        _all.Margin = new Thickness(8, 0, 0, 0);
        _all.Padding = new Thickness(10, 4, 10, 4);
        _all.Foreground = (Brush)Application.Current.Resources["Fg"];
        _all.Background = (Brush)Application.Current.Resources["Panel2"];
        DockPanel.SetDock(_all, Dock.Right);
        top.Children.Add(_all);
        _search.ToolTip = Loc.T("Cerca per nome (italiano o inglese) o codice esadecimale", "Search by name (English or Italian) or hex code");
        top.Children.Add(_search);
        _search.TextChanged += (_, _) => Fill();
        _all.Click += (_, _) => Fill();

        var sv = new ScrollViewer { Content = _grid, Margin = new Thickness(10, 0, 10, 10), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(sv);
        Content = root;
        Loaded += (_, _) => { _search.Focus(); Fill(); };
    }

    void Fill()
    {
        _grid.Children.Clear();
        var q = _search.Text.Trim().ToLowerInvariant();
        IEnumerable<(string Hex, string Name)> items;
        if (_all.IsChecked == true)
        {
            items = AllGlyphs().Select(h => (h, Named.FirstOrDefault(n => n.Hex == h).Name ?? h));
            if (q != "") items = items.Where(i => i.Hex.ToLowerInvariant().Contains(q) || i.Name.ToLowerInvariant().Contains(q)
                || Named.Any(n => n.Hex == i.Hex && n.Tags.Contains(q)));
        }
        else
        {
            items = Named.Where(n => q == "" || n.Name.ToLowerInvariant().Contains(q) || n.Tags.Contains(q) || n.Hex.ToLowerInvariant() == q)
                .Select(n => (n.Hex, n.Name));
        }
        foreach (var (hex, name) in items.Take(1500)) _grid.Children.Add(Tile(hex, name));
    }

    static List<string>? _allGlyphs;

    static List<string> AllGlyphs()
    {
        if (_allGlyphs != null) return _allGlyphs;
        var list = new List<string>();
        var tf = new Typeface(IconRenderer.IconFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        if (tf.TryGetGlyphTypeface(out var gt))
            foreach (var cp in gt.CharacterToGlyphMap.Keys.Where(c => c >= 0xE700 && c <= 0xF8FF).OrderBy(c => c))
                list.Add(cp.ToString("X4"));
        return _allGlyphs = list;
    }

    UIElement Tile(string hex, string name)
    {
        var b = new Button
        {
            Width = 104, Height = 84, Margin = new Thickness(4), ToolTip = $"{name} (U+{hex})",
            Content = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = IconRenderer.GlyphChar(hex), FontFamily = IconRenderer.IconFont, FontSize = 28, HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = name, FontSize = 11, Foreground = (Brush)Application.Current.Resources["Muted"], HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 92, Margin = new Thickness(0, 6, 0, 0) },
                },
            },
        };
        b.Click += (_, _) =>
        {
            Selected = hex;
            SelectedName = name == hex ? null : name;
            DialogResult = true;
        };
        return b;
    }
}
