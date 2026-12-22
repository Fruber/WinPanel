using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using WinPanel.Services;

namespace WinPanel.Views;

/// <summary>Scelta di un glifo dal font di icone di Windows (Segoe Fluent Icons / MDL2 Assets).</summary>
public sealed class IconPicker : Window
{
    public string? Selected { get; private set; }
    public string? SelectedName { get; private set; }

    /// <summary>Glifi con nome (per la ricerca); "Tutti" mostra l'intero font.</summary>
    static readonly (string Hex, string Name, string Tags)[] Named =
    {
        ("E8C8", "Copia", "copy"), ("E8C6", "Taglia", "cut"), ("E77F", "Incolla", "paste appunti"), ("E7A7", "Annulla", "undo"),
        ("E7A6", "Ripeti", "redo"), ("E8B3", "Seleziona", "select all"), ("E74E", "Salva", "save"), ("E721", "Cerca", "search find"),
        ("E749", "Stampa", "print"), ("E74D", "Elimina", "delete cestino trash"), ("E710", "Aggiungi", "add plus"),
        ("E738", "Rimuovi", "minus"), ("E70F", "Modifica", "edit pencil"), ("E8E5", "Apri file", "open"), ("E8A5", "Documento", "document file"),
        ("E8B7", "Cartella", "folder explorer"), ("E8F1", "Libreria", "library"), ("E896", "Download", "download"),
        ("E898", "Upload", "upload"), ("E895", "Sincronizza", "sync"), ("E72C", "Aggiorna", "refresh reload"), ("E72D", "Condividi", "share"),
        ("E71B", "Link", "link"), ("E753", "Cloud", "cloud"), ("E774", "Web", "globe browser internet"), ("E909", "Mondo", "world"),
        ("E715", "Posta", "mail email"), ("E8BD", "Messaggio", "chat message"), ("E717", "Telefono", "phone call"),
        ("E77B", "Contatto", "contact person"), ("E716", "Persone", "people team"), ("E787", "Calendario", "calendar"),
        ("E823", "Orologio", "clock time"), ("E7ED", "Sveglia", "alarm"), ("E916", "Cronometro", "stopwatch timer"),
        ("E713", "Impostazioni", "settings gear"), ("E80F", "Home", "home casa"), ("E72E", "Blocca", "lock"), ("E785", "Sblocca", "unlock"),
        ("E7E8", "Spegni", "power shutdown"), ("E708", "Sospendi", "sleep moon"), ("E777", "Riavvia", "restart"),
        ("E7F4", "Desktop", "monitor desktop tv"), ("E7F8", "PC", "computer device"), ("E7C4", "Finestre", "task view"),
        ("E737", "Schermo intero", "fullscreen"), ("E740", "Ingrandisci", "maximize"), ("E921", "Riduci", "minimize"),
        ("E8BB", "Chiudi", "close x"), ("E711", "Annulla x", "cancel"), ("E8FB", "OK", "accept check"), ("E90C", "A sinistra", "dock left snap"),
        ("E90D", "A destra", "dock right snap"), ("E722", "Fotocamera", "camera screenshot"), ("E91B", "Foto", "photo image"),
        ("E714", "Video", "video"), ("E8B8", "Webcam", "webcam"), ("E8D6", "Musica", "music audio"), ("E768", "Play", "play"),
        ("E769", "Pausa", "pause"), ("E71A", "Stop", "stop"), ("E893", "Successivo", "next skip"), ("E892", "Precedente", "previous back"),
        ("E8B1", "Casuale", "shuffle"), ("E8EE", "Ripeti tutto", "repeat"), ("E767", "Volume", "volume speaker"),
        ("E995", "Volume +", "volume up"), ("E993", "Volume -", "volume down"), ("E74F", "Muto", "mute"),
        ("E720", "Microfono", "mic microphone"), ("EC54", "Mic spento", "mic off"), ("E7F6", "Cuffie", "headphones"),
        ("E7F5", "Altoparlanti", "speakers"), ("E706", "Luminosità", "brightness sun"), ("E701", "WiFi", "wifi"),
        ("E702", "Bluetooth", "bluetooth"), ("E839", "Rete", "ethernet network"), ("E83F", "Batteria", "battery"),
        ("E765", "Tastiera", "keyboard"), ("E962", "Mouse", "mouse"), ("E76E", "Emoji", "emoji smile"), ("E8C1", "Traduci", "translate"),
        ("E8D2", "Carattere", "font"), ("E8DD", "Grassetto", "bold"), ("E8DB", "Corsivo", "italic"), ("E8DC", "Sottolineato", "underline"),
        ("E8E4", "Allinea", "align left"), ("E8FD", "Elenco", "list bullets"), ("E7A8", "Ritaglia", "crop"), ("E790", "Colore", "color paint"),
        ("EDC6", "Penna", "pen ink"), ("E943", "Codice", "code developer"), ("E756", "Terminale", "command prompt cmd console"),
        ("EBE8", "Bug", "debug"), ("E90F", "Strumenti", "repair tools"), ("E9D9", "Diagnostica", "diagnostic task manager"),
        ("E9F5", "Processore", "cpu processing"), ("EA18", "Scudo", "shield security"), ("E8EF", "Calcolatrice", "calculator"),
        ("E7FC", "Giochi", "game controller"), ("E990", "Xbox", "xbox"), ("E719", "Negozio", "shop store"), ("E734", "Preferito", "star favorite"),
        ("EB51", "Cuore", "heart love"), ("E718", "Fissa", "pin"), ("E7C1", "Bandiera", "flag"), ("E8EC", "Etichetta", "tag"),
        ("E71C", "Filtro", "filter"), ("E8CB", "Ordina", "sort"), ("EA80", "Lampadina", "lightbulb idea"), ("E754", "Torcia", "flashlight"),
        ("E7BA", "Avviso", "warning"), ("E946", "Info", "info"), ("E897", "Aiuto", "help question"), ("EA8F", "Notifiche", "bell notification"),
        ("E707", "Posizione", "map pin location"), ("E804", "Auto", "car"), ("E709", "Aereo", "airplane"), ("E80A", "Stampante 3D", "3d"),
        ("E72B", "Indietro", "back arrow left"), ("E72A", "Avanti", "forward arrow right"), ("E74A", "Su", "up arrow"),
        ("E74B", "Giù", "down arrow"), ("E76B", "Sinistra", "chevron left"), ("E76C", "Destra", "chevron right"),
        ("E8A3", "Zoom +", "zoom in"), ("E71F", "Zoom -", "zoom out"), ("E712", "Altro", "more dots"), ("E700", "Menu", "hamburger menu"),
        ("E8A4", "Segnalibri", "bookmarks"), ("E7C3", "Pagina", "page"), ("E8F4", "Nuova cartella", "new folder"),
        ("E8F2", "Chat", "chat"), ("E8F3", "Sposta", "move"), ("E81C", "Cronologia", "history"), ("E7EF", "Lampo", "flash"),
        ("E781", "Contatore", "counter"), ("E8AB", "Cambia", "switch"), ("E8E1", "Mi piace", "like thumbs up"),
        ("E8E0", "Non mi piace", "dislike"), ("E7E6", "Gioco", "puzzle"), ("E8B9", "Allegato", "attach clip"),
        ("E81E", "Mappa", "map"), ("F003", "Ramo", "branch git fork"), ("E7C8", "Punto", "breakpoint record dot"),
        ("EA86", "Estensione", "puzzle extension plugin"), ("EC7A", "Strumenti", "developer tools devtools"),
        ("E90A", "Commento", "comment"), ("E8AC", "Rinomina", "rename"), ("E8A7", "Apri in", "open new go"),
        ("E895", "Sincronizza", "rebuild sync refresh"), ("E945", "Fulmine", "lightning hot reload fast"),
        ("E8B0", "Cursore", "cursor pointer"),
        ("E78C", "Salva tutto", "save all"),
        ("E7E6", "Evidenziatore", "highlight marker"), ("E75C", "Gomma", "eraser clear"), ("E790", "Tavolozza", "palette color format"),
        ("E8E3", "Centra", "align center"), ("E8E2", "Allinea a destra", "align right"), ("EA40", "Elenco numerato", "numbering list"),
        ("E1D0", "Calcolatrice", "sum calculator"), ("E825", "Banca", "bank money accounting"), ("EB05", "Torta", "pie chart percent"),
        ("E80A", "Tabella", "table grid"),
        ("E8CA", "Rispondi", "reply mail"), ("E8C2", "Rispondi a tutti", "reply all"), ("E89C", "Inoltra", "forward mail"),
        ("E724", "Invia", "send paper plane"), ("E163", "Appuntamento", "calendar event"), ("E7FB", "Rettangolo", "merge box"), ("EA37", "Righe", "lines list goto"), ("E9F3", "Ricarica", "reload"), ("E80D", "Spina", "plug"), ("EB50", "Casco", "headset"),
    };

    readonly WrapPanel _grid = new();
    readonly TextBox _search = new();
    readonly ToggleButton _all = new() { Content = "Tutti i glifi" };

    public IconPicker()
    {
        Title = "Scegli un'icona";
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
        _search.ToolTip = "Cerca per nome (italiano o inglese) o codice esadecimale";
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
            if (q != "") items = items.Where(i => i.Hex.ToLowerInvariant().Contains(q) || i.Name.ToLowerInvariant().Contains(q));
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
