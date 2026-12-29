using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WinPanel.Model;

/// <summary>Configurazione iniziale: pagine pronte all'uso.</summary>
public static class Defaults
{
    static ButtonDef Key(int pos, string label, string glyph, string keys, string color = "") => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = ActionType.Hotkey, Keys = keys },
    };

    static ButtonDef Cmd(int pos, string label, string glyph, ActionType type, string sub, string color = "", string state = "") => new()
    {
        Pos = pos, Label = label, Color = color, StateSource = state,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = type, Keys = sub },
    };

    static ButtonDef App(int pos, string label, string exe, string args = "")
    {
        var sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var path = File.Exists(Path.Combine(sys, exe)) ? Path.Combine(sys, exe) : Path.Combine(win, exe);
        return new ButtonDef
        {
            Pos = pos, Label = label, StateSource = "running",
            Icon = new IconRef { Kind = IconKind.File, Path = path, FullColor = true },
            Action = new ActionDef { Type = ActionType.Launch, Path = path, Args = args },
        };
    }

    static ButtonDef Link(int pos, string label, string glyph, ActionType type, string target, string color = "") => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = type, Path = target },
    };

    static ButtonDef Typing(int pos, string label, string glyph, string text) => new()
    {
        Pos = pos, Label = label,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = ActionType.Text, Text = text },
    };

    /// <summary>Pagina Claude Code: stato e limiti in alto, pulsanti per il terminale in basso
    /// (i tasti vanno alla finestra in primo piano: il terminale con Claude Code).</summary>
    public static PageDef ClaudePage() => new()
    {
        Id = "claude", Name = "Claude", Type = "claude", Cols = 5, Rows = 1,
        Buttons = new List<ButtonDef>
        {
            Key(0, "Conferma", "E8FB", "Enter", "#059669"),
            Key(1, "Interrompi", "E711", "Esc", "#DC2626"),
            Key(2, "Modalità", "E8AB", "Shift+Tab"),
            Typing(3, "/compact", "E74A", "/compact\n"),
            Typing(4, "/clear", "E894", "/clear\n"),
        },
    };

    static ButtonDef Web(int pos, string label, string glyph, string cmd, string color = "") => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = ActionType.Browser, Keys = cmd },
    };

    /// <summary>Comandi del browser; si apre da sola quando un browser e' in primo piano.</summary>
    public static PageDef BrowserPage() => new()
    {
        Id = "browser", Name = "Browser", Cols = 6, Rows = 3,
        AutoApps = new List<string> { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi" },
        Buttons = new List<ButtonDef>
        {
            Web(0, "Indietro", "E72B", "Back", "#2563EB"),
            Web(1, "Avanti", "E72A", "Forward", "#2563EB"),
            Web(2, "Aggiorna", "E72C", "Reload"),
            Web(3, "Home", "E80F", "Home"),
            Web(4, "Indirizzo", "E774", "Address"),
            Web(5, "Trova", "E721", "Find"),
            Web(6, "Scheda", "E76B", "PrevTab"),
            Web(7, "Nuova", "E710", "NewTab", "#059669"),
            Web(8, "Chiudi", "E8BB", "CloseTab", "#DC2626"),
            Web(9, "Riapri", "E7A7", "ReopenTab"),
            Web(10, "Scheda", "E76C", "NextTab"),
            Web(11, "Privata", "EA18", "Private", "#7C3AED"),
            Web(12, "Zoom -", "E71F", "ZoomOut"),
            Web(13, "100%", "E71E", "ZoomReset"),
            Web(14, "Zoom +", "E8A3", "ZoomIn"),
            Web(15, "Preferito", "E734", "Bookmark"),
            Web(16, "Cronologia", "E81C", "History"),
            Web(17, "Download", "E896", "Downloads"),
        },
    };

    static ButtonDef Code(int pos, string label, string glyph, string cmd, string color = "") => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = ActionType.VsCode, Keys = cmd },
    };

    /// <summary>Comandi di Visual Studio Code; si apre da sola quando VS Code e' in primo piano (processo "Code").</summary>
    public static PageDef VsCodePage() => new()
    {
        Id = "vscode", Name = "VS Code", Cols = 6, Rows = 3,
        AutoApps = new List<string> { "Code", "Code - Insiders", "VSCodium" },
        Buttons = new List<ButtonDef>
        {
            Code(0, "Comandi", "E765", "Palette", "#2563EB"),
            Code(1, "Apri file", "E8E5", "QuickOpen"),
            Code(2, "Salva", "E74E", "Save"),
            Code(3, "Esplora", "E8B7", "Explorer"),
            Code(4, "Cerca", "E721", "Search"),
            Code(5, "Git", "F003", "Git"),
            Code(6, "Terminale", "E756", "Terminal", "#475569"),
            Code(7, "Laterale", "E90C", "Sidebar"),
            Code(8, "Formatta", "E8E4", "Format"),
            Code(9, "Commenta", "E90A", "Comment"),
            Code(10, "Rinomina", "E8AC", "Rename"),
            Code(11, "Definizione", "E8A7", "Definition"),
            Code(12, "Avvia", "E768", "Debug", "#059669"),
            Code(13, "Passo", "E72A", "StepOver"),
            Code(14, "Entra", "E74B", "StepInto"),
            Code(15, "Esci", "E74A", "StepOut"),
            Code(16, "Breakpoint", "E7C8", "Breakpoint"),
            Code(17, "Stop", "E71A", "StopDebug", "#DC2626"),
        },
    };

    static ButtonDef Vs(int pos, string label, string glyph, string cmd, string color = "") => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = ActionType.VisualStudio, Keys = cmd },
    };

    /// <summary>Comandi di Visual Studio; si apre da sola quando Visual Studio e' in primo piano (processo "devenv").</summary>
    public static PageDef VisualStudioPage() => new()
    {
        Id = "vs", Name = "Visual Studio", Cols = 6, Rows = 3,
        AutoApps = new List<string> { "devenv" },
        Buttons = new List<ButtonDef>
        {
            Vs(0, "Compila", "E90F", "Build", "#7C3AED"),
            Vs(1, "Ricompila", "E895", "Rebuild"),
            Vs(2, "Avvia", "E768", "Debug", "#059669"),
            Vs(3, "No debug", "E768", "Run"),
            Vs(4, "Riavvia", "E777", "RestartDebug"),
            Vs(5, "Stop", "E71A", "StopDebug", "#DC2626"),
            Vs(6, "Passo", "E72A", "StepOver"),
            Vs(7, "Entra", "E74B", "StepInto"),
            Vs(8, "Esci", "E74A", "StepOut"),
            Vs(9, "Breakpoint", "E7C8", "Breakpoint"),
            Vs(10, "Al cursore", "E8B0", "RunToCursor"),
            Vs(11, "Hot reload", "E945", "HotReload", "#D97706"),
            Vs(12, "Commenta", "E90A", "Comment"),
            Vs(13, "Decomm.", "E894", "Uncomment"),
            Vs(14, "Formatta", "E8E4", "Format"),
            Vs(15, "Rinomina", "E8AC", "Rename"),
            Vs(16, "Definizione", "E8A7", "Definition"),
            Vs(17, "Riferimenti", "E71B", "References"),
        },
    };

    static ButtonDef Npp(int pos, string label, string glyph, string cmd, string color = "") => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = ActionType.NotepadPP, Keys = cmd },
    };

    /// <summary>Comandi di Notepad++; si apre da sola quando Notepad++ e' in primo piano.</summary>
    public static PageDef NotepadPPPage()
    {
        var macro = Npp(17, "Macro", "E768", "MacroPlay", "#D97706");
        macro.LongAction = new ActionDef { Type = ActionType.NotepadPP, Keys = "MacroRecord" };   // lunga: registra/ferma
        return new PageDef
        {
            Id = "npp", Name = "Notepad++", Cols = 6, Rows = 3,
            AutoApps = new List<string> { "notepad++" },
            Buttons = new List<ButtonDef>
            {
                Npp(0, "Nuovo", "E7C3", "New", "#059669"),
                Npp(1, "Apri", "E8E5", "Open"),
                Npp(2, "Salva", "E74E", "Save", "#2563EB"),
                Npp(3, "Salva tutto", "E78C", "SaveAll"),
                Npp(4, "Chiudi", "E8BB", "Close"),
                Npp(5, "Riapri", "E7A7", "Reopen"),
                Npp(6, "Trova", "E721", "Find"),
                Npp(7, "Sostituisci", "E8AB", "Replace"),
                Npp(8, "Nei file", "E8B7", "FindInFiles"),
                Npp(9, "Vai a riga", "EA37", "GoToLine"),
                Npp(10, "Segnalibro", "E7C1", "Bookmark"),
                Npp(11, "Succ. segn.", "E893", "NextBookmark"),
                Npp(12, "Duplica", "E8C8", "Duplicate"),
                Npp(13, "Elimina riga", "E74D", "DeleteLine"),
                Npp(14, "Riga su", "E74A", "LineUp"),
                Npp(15, "Riga giù", "E74B", "LineDown"),
                Npp(16, "Commenta", "E90A", "Comment"),
                macro,
            },
        };
    }

    static ButtonDef Office(ActionType t, int pos, string label, string glyph, string cmd, string color = "") => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = t, Keys = cmd },
    };

    /// <summary>Comandi di Word; si apre da sola quando Word e' in primo piano.</summary>
    public static PageDef WordPage() => new()
    {
        Id = "word", Name = "Word", Cols = 6, Rows = 3,
        AutoApps = new List<string> { "WINWORD" },
        Buttons = new List<ButtonDef>
        {
            Office(ActionType.Word, 0, "Grassetto", "E8DD", "Bold"),
            Office(ActionType.Word, 1, "Corsivo", "E8DB", "Italic"),
            Office(ActionType.Word, 2, "Sottolin.", "E8DC", "Underline"),
            Office(ActionType.Word, 3, "Evidenzia", "E7E6", "Highlight", "#D97706"),
            Office(ActionType.Word, 4, "Pulisci", "E75C", "ClearFormatting"),
            Office(ActionType.Word, 5, "Copia formato", "E790", "FormatPainter"),
            Office(ActionType.Word, 6, "Sinistra", "E8E4", "AlignLeft"),
            Office(ActionType.Word, 7, "Centro", "E8E3", "AlignCenter"),
            Office(ActionType.Word, 8, "Destra", "E8E2", "AlignRight"),
            Office(ActionType.Word, 9, "Giustifica", "E1A2", "AlignJustify"),
            Office(ActionType.Word, 10, "Elenco", "E8FD", "Bullets"),
            Office(ActionType.Word, 11, "Numerato", "EA40", "Numbering"),
            Office(ActionType.Word, 12, "Titolo 1", "E8D2", "Heading1", "#2563EB"),
            Office(ActionType.Word, 13, "Titolo 2", "E8D3", "Heading2", "#2563EB"),
            Office(ActionType.Word, 14, "Normale", "E8E9", "Normal"),
            Office(ActionType.Word, 15, "Revisioni", "E70F", "ReviewTrackChanges"),
            Office(ActionType.Word, 16, "Commento", "E90A", "ReviewNewComment"),
            Office(ActionType.Word, 17, "Salva", "E74E", "FileSave", "#059669"),
        },
    };

    /// <summary>Comandi di Excel; si apre da sola quando Excel e' in primo piano.</summary>
    public static PageDef ExcelPage() => new()
    {
        Id = "excel", Name = "Excel", Cols = 6, Rows = 3,
        AutoApps = new List<string> { "EXCEL" },
        Buttons = new List<ButtonDef>
        {
            Office(ActionType.Excel, 0, "Somma", "E1D0", "AutoSum", "#059669"),
            Office(ActionType.Excel, 1, "Ordina A-Z", "E74A", "SortAsc"),
            Office(ActionType.Excel, 2, "Ordina Z-A", "E74B", "SortDesc"),
            Office(ActionType.Excel, 3, "Filtro", "E71C", "Filter"),
            Office(ActionType.Excel, 4, "Unisci", "E7FB", "MergeCenter"),
            Office(ActionType.Excel, 5, "A capo", "E7BC", "WrapText"),
            Office(ActionType.Excel, 6, "Contabilità", "E825", "AccountingFormat"),
            Office(ActionType.Excel, 7, "Percentuale", "EB05", "PercentStyle"),
            Office(ActionType.Excel, 8, "Decimali +", "E710", "DecimalsIncrease"),
            Office(ActionType.Excel, 9, "Decimali -", "E738", "DecimalsDecrease"),
            Office(ActionType.Excel, 10, "Blocca", "E718", "FreezePanes"),
            Office(ActionType.Excel, 11, "Tabella", "E80A", "TableInsertExcel", "#2563EB"),
            Office(ActionType.Excel, 12, "+ Riga", "E710", "SheetRowsInsert"),
            Office(ActionType.Excel, 13, "+ Colonna", "E710", "SheetColumnsInsert"),
            Office(ActionType.Excel, 14, "- Riga", "E738", "SheetRowsDelete"),
            Office(ActionType.Excel, 15, "- Colonna", "E738", "SheetColumnsDelete"),
            Office(ActionType.Excel, 16, "Incolla valori", "E77F", "PasteValues"),
            Office(ActionType.Excel, 17, "Salva", "E74E", "FileSave", "#059669"),
        },
    };

    static ButtonDef Ecl(int pos, string label, string glyph, string cmd, string color = "") => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = ActionType.Eclipse, Keys = cmd },
    };

    /// <summary>Comandi di Eclipse; si apre da sola con Eclipse, STM32CubeIDE o CodeWarrior in primo piano.</summary>
    public static PageDef EclipsePage() => new()
    {
        Id = "eclipse", Name = "Eclipse", Cols = 6, Rows = 3,
        AutoApps = new List<string> { "eclipse", "stm32cubeide", "cwide" },
        Buttons = new List<ButtonDef>
        {
            Ecl(0, "Salva", "E74E", "Save", "#2563EB"),
            Ecl(1, "Salva tutto", "E78C", "SaveAll"),
            Ecl(2, "Apri risorsa", "E8E5", "OpenResource"),
            Ecl(3, "Accesso rap.", "E765", "QuickAccess"),
            Ecl(4, "Cerca", "E721", "Search"),
            Ecl(5, "Formatta", "E8E4", "Format"),
            Ecl(6, "Commenta", "E90A", "Comment"),
            Ecl(7, "Correggi", "E90F", "QuickFix"),
            Ecl(8, "Rinomina", "E8AC", "Rename"),
            Ecl(9, "Dichiarazione", "E8A7", "Declaration"),
            Ecl(10, "Breakpoint", "E7C8", "Breakpoint"),
            Ecl(11, "Compila", "E9F5", "Build", "#7C3AED"),
            Ecl(12, "Debug", "EBE8", "Debug", "#059669"),
            Ecl(13, "Esegui", "E768", "Run"),
            Ecl(14, "Passo", "E72A", "StepOver"),
            Ecl(15, "Entra", "E74B", "StepInto"),
            Ecl(16, "Riprendi", "E893", "Resume"),
            Ecl(17, "Termina", "E71A", "Terminate", "#DC2626"),
        },
    };

    static ButtonDef Olk(int pos, string label, string glyph, string cmd, string color = "") => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = ActionType.Outlook, Keys = cmd },
    };

    /// <summary>Comandi di Outlook; si apre da sola con il nuovo Outlook (olk) o Outlook classico in primo piano.</summary>
    public static PageDef OutlookPage() => new()
    {
        Id = "outlook", Name = "Outlook", Cols = 6, Rows = 3,
        AutoApps = new List<string> { "OUTLOOK", "olk" },
        Buttons = new List<ButtonDef>
        {
            Olk(0, "Nuova", "E715", "NewMail", "#2563EB"),
            Olk(1, "Rispondi", "E8CA", "Reply"),
            Olk(2, "A tutti", "E8C2", "ReplyAll"),
            Olk(3, "Inoltra", "E89C", "Forward"),
            Olk(4, "Invia", "E724", "Send", "#059669"),
            Olk(5, "Elimina", "E74D", "Delete", "#DC2626"),
            Olk(6, "Letto", "E8C3", "MarkRead"),
            Olk(7, "Da leggere", "E715", "MarkUnread"),
            Olk(8, "Contrass.", "E7C1", "Flag", "#D97706"),
            Olk(9, "Archivia", "E7B8", "Archive"),
            Olk(10, "Sposta", "E8DE", "Move"),
            Olk(11, "Cerca", "E721", "Search"),
            Olk(12, "Posta", "E715", "Mail"),
            Olk(13, "Calendario", "E787", "Calendar"),
            Olk(14, "Contatti", "E77B", "Contacts"),
            Olk(15, "Attività", "E762", "Tasks"),
            Olk(16, "Appuntam.", "E163", "NewAppointment"),
            Olk(17, "Invia/ricevi", "E895", "SendReceive"),
        },
    };

    static ButtonDef Cmd2(ActionType t, int pos, string label, string glyph, string cmd, string color = "") => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = t, Keys = cmd },
    };

    /// <summary>Esplora file; si apre da sola con una finestra di Esplora file in primo piano (non il desktop).</summary>
    public static PageDef ExplorerPage()
    {
        const ActionType E = ActionType.Explorer;
        return new PageDef
        {
            Id = "explorer", Name = "Esplora file", Cols = 6, Rows = 3,
            AutoApps = new List<string> { "explorer" },
            Buttons = new List<ButtonDef>
            {
                Cmd2(E, 0, "Indietro", "E72B", "Back", "#2563EB"), Cmd2(E, 1, "Avanti", "E72A", "Forward", "#2563EB"),
                Cmd2(E, 2, "Su", "E74A", "Up"), Cmd2(E, 3, "Aggiorna", "E72C", "Refresh"),
                Cmd2(E, 4, "Indirizzo", "E774", "Address"), Cmd2(E, 5, "Cerca", "E721", "Search"),
                Cmd2(E, 6, "Nuova cartella", "E8F4", "NewFolder", "#059669"), Cmd2(E, 7, "Rinomina", "E8AC", "Rename"),
                Cmd2(E, 8, "Elimina", "E74D", "Delete", "#DC2626"), Cmd2(E, 9, "Proprietà", "E946", "Properties"),
                Cmd2(E, 10, "Copia percorso", "E8C8", "CopyPath"), Cmd2(E, 11, "Nascosti", "E7B3", "ToggleHidden"),
                Cmd2(E, 12, "Nuova scheda", "E710", "NewTab"), Cmd2(E, 13, "Chiudi scheda", "E8BB", "CloseTab"),
                Cmd2(E, 14, "Anteprima", "E8A1", "PreviewPane"), Cmd2(E, 15, "Dettagli", "EA37", "ViewDetails"),
                Cmd2(E, 16, "Terminale qui", "E756", "TerminalHere", "#475569"), Cmd2(E, 17, "VS Code qui", "E943", "VsCodeHere", "#2563EB"),
            },
        };
    }

    /// <summary>Terminale Windows; si apre da sola con il Terminale o una console di PowerShell/cmd in primo piano.</summary>
    public static PageDef TerminalPage()
    {
        const ActionType T = ActionType.Terminal;
        return new PageDef
        {
            Id = "terminal", Name = "Terminale", Cols = 6, Rows = 3,
            AutoApps = new List<string> { "WindowsTerminal", "OpenConsole", "conhost", "pwsh", "powershell", "cmd" },
            Buttons = new List<ButtonDef>
            {
                Cmd2(T, 0, "Nuova scheda", "E710", "NewTab", "#059669"), Cmd2(T, 1, "Chiudi", "E8BB", "CloseTab"),
                Cmd2(T, 2, "Scheda", "E76B", "PrevTab"), Cmd2(T, 3, "Scheda", "E76C", "NextTab"),
                Cmd2(T, 4, "Dividi", "E8A9", "Split"), Cmd2(T, 5, "Comandi", "E765", "Palette"),
                Cmd2(T, 6, "Copia", "E8C8", "Copy"), Cmd2(T, 7, "Incolla", "E77F", "Paste"),
                Cmd2(T, 8, "Interrompi", "E711", "Interrupt", "#DC2626"), Cmd2(T, 9, "Pulisci", "E75C", "Clear"),
                Cmd2(T, 10, "Ripeti ultimo", "E7A6", "RunLast", "#2563EB"), Cmd2(T, 11, "Cerca", "E721", "Find"),
                Cmd2(T, 12, "Riquadro", "E72B", "FocusLeft"), Cmd2(T, 13, "Riquadro", "E72A", "FocusRight"),
                Cmd2(T, 14, "Riquadro", "E74A", "FocusUp"), Cmd2(T, 15, "Riquadro", "E74B", "FocusDown"),
                Cmd2(T, 16, "Testo -", "E71F", "ZoomOut"), Cmd2(T, 17, "Testo +", "E8A3", "ZoomIn"),
            },
        };
    }

    /// <summary>VLC; si apre da sola con VLC in primo piano.</summary>
    public static PageDef VlcPage()
    {
        const ActionType V = ActionType.Vlc;
        return new PageDef
        {
            Id = "vlc", Name = "VLC", Cols = 6, Rows = 3,
            AutoApps = new List<string> { "vlc" },
            Buttons = new List<ButtonDef>
            {
                Cmd2(V, 0, "Apri", "E8E5", "Open"), Cmd2(V, 1, "Precedente", "E892", "Prev"),
                Cmd2(V, 2, "Play / Pausa", "E768", "PlayPause", "#EA580C"), Cmd2(V, 3, "Successivo", "E893", "Next"),
                Cmd2(V, 4, "Stop", "E71A", "Stop"), Cmd2(V, 5, "Schermo intero", "E740", "FullScreen"),
                Cmd2(V, 6, "- 1 min", "E72B", "Back60"), Cmd2(V, 7, "- 10 s", "E72B", "Back10"),
                Cmd2(V, 8, "+ 10 s", "E72A", "Forward10"), Cmd2(V, 9, "+ 1 min", "E72A", "Forward60"),
                Cmd2(V, 10, "Più lento", "E74B", "Slower"), Cmd2(V, 11, "Più veloce", "E74A", "Faster"),
                Cmd2(V, 12, "Volume -", "E993", "VolumeDown"), Cmd2(V, 13, "Muto", "E74F", "Mute"),
                Cmd2(V, 14, "Volume +", "E995", "VolumeUp"), Cmd2(V, 15, "Sottotitoli", "E7F0", "Subtitles"),
                Cmd2(V, 16, "Audio", "E8D6", "AudioTrack"), Cmd2(V, 17, "Istantanea", "E722", "Snapshot"),
            },
        };
    }

    /// <summary>YouTube Music (app web): controlli multimediali di Windows, che funzionano anche se la finestra non e' in
    /// primo piano; si apre da sola quando la finestra di YouTube Music e' in primo piano (riconosciuta dal titolo).</summary>
    public static PageDef YouTubeMusicPage()
    {
        // collegamento dell'app installata dal browser (menu Start), altrimenti il sito
        string? lnk = null;
        foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) })
        {
            try { lnk ??= Directory.EnumerateFiles(root, "YouTube Music.lnk", SearchOption.AllDirectories).FirstOrDefault(); }
            catch { }
        }
        var open = lnk != null
            ? new ButtonDef
            {
                Pos = 0, Label = "YouTube Music",
                Icon = new IconRef { Kind = IconKind.File, Path = lnk, FullColor = true },
                Action = new ActionDef { Type = ActionType.Launch, Path = lnk },   // se e' gia' aperta la porta in primo piano
            }
            : new ButtonDef
            {
                Pos = 0, Label = "YouTube Music", Color = "#DC2626",
                Icon = new IconRef { Kind = IconKind.Glyph, Glyph = "E8D6" },
                Action = new ActionDef { Type = ActionType.Url, Path = "https://music.youtube.com" },
            };
        return new PageDef
        {
            Id = "ytmusic", Name = "YouTube Music", Cols = 4, Rows = 2,
            AutoApps = new List<string> { "title:YouTube Music" },
            Buttons = new List<ButtonDef>
            {
                open,
                Cmd(1, "Precedente", "E892", ActionType.Media, "Prev"),
                Cmd(2, "Play / Pausa", "E768", ActionType.Media, "PlayPause", "#DC2626"),
                Cmd(3, "Successivo", "E893", ActionType.Media, "Next"),
                Cmd(4, "Volume -", "E993", ActionType.Volume, "Down"),
                Cmd(5, "Muto", "E74F", ActionType.Volume, "Mute", "", "mute"),
                Cmd(6, "Volume +", "E995", ActionType.Volume, "Up", "", "volume"),
                new ButtonDef { Pos = 7, Label = "Multimedia", Icon = new IconRef { Kind = IconKind.Glyph, Glyph = "E8D6" }, Local = "page:media" },
            },
        };
    }

    /// <summary>Pulsante che agisce solo con la pressione lunga (es. uscire da una riunione).</summary>
    static ButtonDef LongOnly(ActionType t, int pos, string label, string glyph, string cmd, string color) => new()
    {
        Pos = pos, Label = label, Color = color,
        Icon = new IconRef { Kind = IconKind.Glyph, Glyph = glyph },
        Action = new ActionDef { Type = ActionType.None },
        LongAction = new ActionDef { Type = t, Keys = cmd },
    };

    /// <summary>PowerPoint: presentazione e modifica; si apre da sola con PowerPoint in primo piano.</summary>
    public static PageDef PowerPointPage()
    {
        const ActionType P = ActionType.PowerPoint;
        return new PageDef
        {
            Id = "powerpoint", Name = "PowerPoint", Cols = 6, Rows = 3,
            AutoApps = new List<string> { "POWERPNT" },
            Buttons = new List<ButtonDef>
            {
                Cmd2(P, 0, "Dall'inizio", "E768", "SlideShowFromBeginning", "#EA580C"), Cmd2(P, 1, "Da qui", "E7F4", "SlideShowFromCurrent"),
                Cmd2(P, 2, "Indietro", "E72B", "ShowPrev", "#2563EB"), Cmd2(P, 3, "Avanti", "E72A", "ShowNext", "#2563EB"),
                Cmd2(P, 4, "Nero", "E9A6", "ShowBlack", "#111827"), Cmd2(P, 5, "Termina", "E71A", "ShowEnd", "#DC2626"),
                Cmd2(P, 6, "Prima", "E892", "ShowFirst"), Cmd2(P, 7, "Ultima", "E893", "ShowLast"),
                Cmd2(P, 8, "Penna", "EDC6", "ShowPen"), Cmd2(P, 9, "Nuova", "E710", "SlideNew", "#059669"),
                Cmd2(P, 10, "Duplica", "E8C8", "DuplicateSelectedSlides"), Cmd2(P, 11, "Nascondi", "E7B3", "SlideHide"),
                Cmd2(P, 12, "Grassetto", "E8DD", "Bold"), Cmd2(P, 13, "Corsivo", "E8DB", "Italic"),
                Cmd2(P, 14, "Testo", "E8D2", "TextBoxInsert"), Cmd2(P, 15, "Immagine", "E91B", "PictureInsertFromFile"),
                Cmd2(P, 16, "Sequenza", "E80A", "ViewSlideSorterView"), Cmd2(P, 17, "Salva", "E74E", "FileSave"),
            },
        };
    }

    /// <summary>Microsoft Teams (nuovo e classico); si apre da sola con Teams in primo piano.</summary>
    public static PageDef TeamsPage()
    {
        const ActionType T = ActionType.Teams;
        return new PageDef
        {
            Id = "teams", Name = "Teams", Cols = 4, Rows = 3,
            AutoApps = new List<string> { "ms-teams", "Teams" },
            Buttons = new List<ButtonDef>
            {
                Cmd2(T, 0, "Microfono", "E720", "Mute", "#2563EB"), Cmd2(T, 1, "Videocamera", "E714", "Camera", "#2563EB"),
                Cmd2(T, 2, "Alza la mano", "E8E1", "Hand", "#D97706"), Cmd2(T, 3, "Condividi", "E72D", "Share"),
                Cmd2(T, 4, "Accetta video", "E714", "AcceptVideo", "#059669"), Cmd2(T, 5, "Accetta audio", "E717", "AcceptAudio", "#059669"),
                Cmd2(T, 6, "Rifiuta", "E778", "Decline"), LongOnly(T, 7, "Esci (tieni)", "E778", "Leave", "#DC2626"),
                Cmd2(T, 8, "Chat", "E8BD", "Chat"), Cmd2(T, 9, "Calendario", "E787", "Calendar"),
                Cmd2(T, 10, "Attività", "EA8F", "Activity"),
                Cmd(11, "Mic del PC", "EC54", ActionType.Mic, "Mute", "", "micmute"),
            },
        };
    }

    /// <summary>Google Meet nel browser; si apre da sola con la scheda di Meet in primo piano (titolo "Meet - ...").</summary>
    public static PageDef MeetPage()
    {
        const ActionType M = ActionType.Meet;
        return new PageDef
        {
            Id = "meet", Name = "Google Meet", Cols = 4, Rows = 2,
            AutoApps = new List<string> { "title:Meet - ", "title:Google Meet" },
            Buttons = new List<ButtonDef>
            {
                Cmd2(M, 0, "Microfono", "E720", "Mute", "#059669"), Cmd2(M, 1, "Videocamera", "E714", "Camera", "#059669"),
                Cmd2(M, 2, "Alza la mano", "E8E1", "Hand", "#D97706"), LongOnly(M, 3, "Esci (tieni)", "E778", "Leave", "#DC2626"),
                Cmd2(M, 4, "Chat", "E8BD", "Chat"), Cmd2(M, 5, "Sottotitoli", "E7F0", "Captions"),
                Cmd(6, "Mic del PC", "EC54", ActionType.Mic, "Mute", "", "micmute"),
                Cmd(7, "Audio muto", "E74F", ActionType.Volume, "Mute", "", "mute"),
            },
        };
    }

    public static AppConfig Create()
    {
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var c = new AppConfig();

        c.Pages.Add(new PageDef
        {
            Id = "office", Name = "Scorciatoie", Cols = 5, Rows = 3,
            Buttons = new List<ButtonDef>
            {
                Key(0, "Copia", "E8C8", "Ctrl+C", "#2563EB"),
                Key(1, "Taglia", "E8C6", "Ctrl+X", "#7C3AED"),
                Key(2, "Incolla", "E77F", "Ctrl+V", "#059669"),
                Key(3, "Annulla", "E7A7", "Ctrl+Z"),
                Key(4, "Ripeti", "E7A6", "Ctrl+Y"),
                Key(5, "Seleziona", "E8B3", "Ctrl+A"),
                Key(6, "Salva", "E74E", "Ctrl+S"),
                Key(7, "Cerca", "E721", "Ctrl+F"),
                Key(8, "Appunti", "E77F", "Win+V"),
                Key(9, "Emoji", "E76E", "Win+."),
                Key(10, "Desktop", "E7F4", "Win+D"),
                Key(11, "Cattura", "E722", "Win+Shift+S"),
                Key(12, "Finestre", "E7C4", "Win+Tab"),
                Key(13, "Esplora", "E8B7", "Win+E"),
                Cmd(14, "Blocca", "E72E", ActionType.System, "Lock", "#DC2626"),
            },
        });

        c.Pages.Add(new PageDef
        {
            Id = "apps", Name = "Programmi", Cols = 4, Rows = 3,
            Buttons = new List<ButtonDef>
            {
                App(0, "Esplora file", "explorer.exe"),
                Link(1, "Browser", "E774", ActionType.Url, "https://www.google.com"),
                App(2, "Blocco note", "notepad.exe"),
                App(3, "Calcolatrice", "calc.exe"),
                App(4, "Prompt", "cmd.exe"),
                App(5, "Task Manager", "Taskmgr.exe"),
                Link(6, "Impostazioni", "E713", ActionType.Url, "ms-settings:"),
                App(7, "Pannello", "control.exe"),
                Link(8, "Download", "E896", ActionType.Folder, Path.Combine(user, "Downloads")),
                Link(9, "Documenti", "E8A5", ActionType.Folder, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
                Link(10, "Cestino", "E74D", ActionType.Url, "shell:RecycleBinFolder"),
                new ButtonDef { Pos = 11, Label = "Altre pagine", Icon = new IconRef { Kind = IconKind.Glyph, Glyph = "E76C" }, Local = "page_next" },
            },
        });

        c.Pages.Add(ExplorerPage());
        c.Pages.Add(TerminalPage());
        c.Pages.Add(BrowserPage());
        c.BrowserPageAdded = true;
        c.Pages.Add(VsCodePage());
        c.VsCodePageAdded = true;
        c.Pages.Add(VisualStudioPage());
        c.VisualStudioPageAdded = true;
        c.Pages.Add(EclipsePage());
        c.EclipsePageAdded = true;
        c.Pages.Add(NotepadPPPage());
        c.NotepadPPPageAdded = true;
        c.Pages.Add(WordPage());
        c.Pages.Add(ExcelPage());
        c.OfficePagesAdded = true;
        c.Pages.Add(OutlookPage());
        c.OutlookPageAdded = true;
        c.Pages.Add(PowerPointPage());
        c.Pages.Add(TeamsPage());
        c.Pages.Add(MeetPage());
        c.MeetingPagesAdded = true;

        c.Pages.Add(new PageDef
        {
            Id = "audio", Name = "Audio", Cols = 4, Rows = 2,
            Buttons = new List<ButtonDef>
            {
                Cmd(0, "Precedente", "E892", ActionType.Media, "Prev"),
                Cmd(1, "Play / Pausa", "E768", ActionType.Media, "PlayPause", "#2563EB"),
                Cmd(2, "Successivo", "E893", ActionType.Media, "Next"),
                Cmd(3, "Stop", "E71A", ActionType.Media, "Stop"),
                Cmd(4, "Volume -", "E993", ActionType.Volume, "Down"),
                Cmd(5, "Muto", "E74F", ActionType.Volume, "Mute", "", "mute"),
                Cmd(6, "Volume +", "E995", ActionType.Volume, "Up"),
                Cmd(7, "Microfono", "E720", ActionType.Mic, "Mute", "", "micmute"),
            },
        });

        c.Pages.Add(new PageDef { Id = "media", Name = "Multimedia", Type = "media" });
        c.Pages.Add(YouTubeMusicPage());
        c.Pages.Add(VlcPage());
        c.ToolPagesAdded = true;
        c.Pages.Add(ClaudePage());
        c.ClaudePageAdded = true;
        c.Pages.Add(new PageDef { Id = "stats", Name = "Stato PC", Type = "stats" });
        c.Pages.Add(new PageDef { Id = "notif", Name = "Notifiche", Type = "notifications" });
        c.Pages.Add(new PageDef { Id = "clock", Name = "Orologio", Type = "clock" });
        c.DefaultPageId = "office";
        return c;
    }
}
