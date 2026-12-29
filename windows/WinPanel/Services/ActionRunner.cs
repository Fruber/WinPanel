using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
        (ActionType.Media, "PlayPause", Loc.T("Play / Pausa", "Play / Pause")), (ActionType.Media, "Next", Loc.T("Brano successivo", "Next track")),
        (ActionType.Media, "Prev", Loc.T("Brano precedente", "Previous track")), (ActionType.Media, "Stop", "Stop"),
        (ActionType.Volume, "Up", "Volume +"), (ActionType.Volume, "Down", "Volume -"),
        (ActionType.Volume, "Mute", Loc.T("Muto (alterna)", "Mute (toggle)")), (ActionType.Volume, "Set", Loc.T("Imposta volume (Valore)", "Set volume (Value)")),
        (ActionType.Mic, "Mute", Loc.T("Microfono muto (alterna)", "Mute microphone (toggle)")),
        (ActionType.System, "Lock", Loc.T("Blocca il PC", "Lock the PC")), (ActionType.System, "Sleep", Loc.T("Sospensione", "Sleep")),
        (ActionType.System, "Shutdown", Loc.T("Spegni", "Shut down")), (ActionType.System, "Restart", Loc.T("Riavvia", "Restart")),
        (ActionType.System, "Logoff", Loc.T("Disconnetti utente", "Sign out")), (ActionType.System, "ShowDesktop", Loc.T("Mostra desktop", "Show desktop")),
        (ActionType.System, "Screenshot", Loc.T("Cattura schermo", "Screenshot")), (ActionType.System, "TaskManager", Loc.T("Gestione attività", "Task Manager")),
        (ActionType.System, "Explorer", Loc.T("Esplora file", "File Explorer")), (ActionType.System, "Run", Loc.T("Esegui...", "Run...")),
        (ActionType.System, "Settings", Loc.T("Impostazioni di Windows", "Windows Settings")), (ActionType.System, "Notifications", Loc.T("Centro notifiche", "Notification center")),
        (ActionType.System, "EmojiPanel", "Emoji"), (ActionType.System, "ClipboardHistory", Loc.T("Cronologia appunti", "Clipboard history")),
        (ActionType.System, "NewDesktop", Loc.T("Nuovo desktop virtuale", "New virtual desktop")), (ActionType.System, "NextDesktop", Loc.T("Desktop successivo", "Next desktop")),
        (ActionType.System, "PrevDesktop", Loc.T("Desktop precedente", "Previous desktop")), (ActionType.System, "MonitorOff", Loc.T("Spegni monitor", "Turn off monitor")),
        (ActionType.Clipboard, "Copy", Loc.T("Copia", "Copy")), (ActionType.Clipboard, "Cut", Loc.T("Taglia", "Cut")), (ActionType.Clipboard, "Paste", Loc.T("Incolla", "Paste")),
        (ActionType.Clipboard, "PastePlain", Loc.T("Incolla senza formato", "Paste without formatting")), (ActionType.Clipboard, "Undo", Loc.T("Annulla", "Undo")),
        (ActionType.Clipboard, "Redo", Loc.T("Ripeti", "Redo")), (ActionType.Clipboard, "SelectAll", Loc.T("Seleziona tutto", "Select all")),
        (ActionType.Clipboard, "Save", Loc.T("Salva", "Save")), (ActionType.Clipboard, "Find", Loc.T("Trova", "Find")), (ActionType.Clipboard, "Print", Loc.T("Stampa", "Print")),
        (ActionType.Clipboard, "New", Loc.T("Nuovo", "New")), (ActionType.Clipboard, "Open", Loc.T("Apri", "Open")),
        (ActionType.Window, "Close", Loc.T("Chiudi finestra", "Close window")), (ActionType.Window, "Minimize", Loc.T("Riduci a icona", "Minimize")),
        (ActionType.Window, "Maximize", Loc.T("Ingrandisci", "Maximize")), (ActionType.Window, "Restore", Loc.T("Ripristina", "Restore")),
        (ActionType.Window, "SnapLeft", Loc.T("Affianca a sinistra", "Snap left")), (ActionType.Window, "SnapRight", Loc.T("Affianca a destra", "Snap right")),
        (ActionType.Window, "Switch", Loc.T("Cambia finestra (Alt+Tab)", "Switch window (Alt+Tab)")), (ActionType.Window, "TaskView", Loc.T("Visualizzazione attività", "Task view")),
        (ActionType.Window, "NewTab", Loc.T("Nuova scheda", "New tab")), (ActionType.Window, "CloseTab", Loc.T("Chiudi scheda", "Close tab")),
        (ActionType.Window, "ReopenTab", Loc.T("Riapri scheda chiusa", "Reopen closed tab")), (ActionType.Window, "NextTab", Loc.T("Scheda successiva", "Next tab")),
        (ActionType.Window, "PrevTab", Loc.T("Scheda precedente", "Previous tab")), (ActionType.Window, "Refresh", Loc.T("Aggiorna", "Refresh")),
        (ActionType.Window, "FullScreen", Loc.T("Schermo intero (F11)", "Full screen (F11)")), (ActionType.Window, "ZoomIn", "Zoom +"),
        (ActionType.Window, "ZoomOut", "Zoom -"),
        (ActionType.Browser, "Back", Loc.T("Indietro", "Back")), (ActionType.Browser, "Forward", Loc.T("Avanti", "Forward")),
        (ActionType.Browser, "Reload", Loc.T("Aggiorna", "Refresh")), (ActionType.Browser, "HardReload", Loc.T("Aggiorna senza cache", "Hard refresh (no cache)")),
        (ActionType.Browser, "Stop", Loc.T("Interrompi caricamento", "Stop loading")), (ActionType.Browser, "Home", Loc.T("Pagina iniziale", "Home page")),
        (ActionType.Browser, "Address", Loc.T("Barra degli indirizzi", "Address bar")), (ActionType.Browser, "Find", Loc.T("Trova nella pagina", "Find in page")),
        (ActionType.Browser, "NewTab", Loc.T("Nuova scheda", "New tab")), (ActionType.Browser, "CloseTab", Loc.T("Chiudi scheda", "Close tab")),
        (ActionType.Browser, "ReopenTab", Loc.T("Riapri scheda chiusa", "Reopen closed tab")), (ActionType.Browser, "NextTab", Loc.T("Scheda successiva", "Next tab")),
        (ActionType.Browser, "PrevTab", Loc.T("Scheda precedente", "Previous tab")), (ActionType.Browser, "FirstTab", Loc.T("Prima scheda", "First tab")),
        (ActionType.Browser, "LastTab", Loc.T("Ultima scheda", "Last tab")), (ActionType.Browser, "DuplicateTab", Loc.T("Duplica scheda", "Duplicate tab")),
        (ActionType.Browser, "NewWindow", Loc.T("Nuova finestra", "New window")), (ActionType.Browser, "Private", Loc.T("Finestra privata / InPrivate", "Private / InPrivate window")),
        (ActionType.Browser, "ZoomIn", "Zoom +"), (ActionType.Browser, "ZoomOut", "Zoom -"),
        (ActionType.Browser, "ZoomReset", "Zoom 100%"), (ActionType.Browser, "Bookmark", Loc.T("Aggiungi ai preferiti", "Add to favorites")),
        (ActionType.Browser, "Bookmarks", Loc.T("Gestione preferiti", "Bookmark manager")), (ActionType.Browser, "History", Loc.T("Cronologia", "History")),
        (ActionType.Browser, "Downloads", Loc.T("Download", "Downloads")), (ActionType.Browser, "DevTools", Loc.T("Strumenti per sviluppatori", "Developer tools")),
        (ActionType.Browser, "FullScreen", Loc.T("Schermo intero", "Full screen")), (ActionType.Browser, "ScrollTop", Loc.T("Inizio pagina", "Top of page")),
        (ActionType.Browser, "ScrollBottom", Loc.T("Fine pagina", "End of page")), (ActionType.Browser, "PageDown", Loc.T("Pagina giù", "Page down")),
        (ActionType.Browser, "PageUp", Loc.T("Pagina su", "Page up")),
        (ActionType.VsCode, "Palette", Loc.T("Riga di comando", "Command line")), (ActionType.VsCode, "QuickOpen", Loc.T("Apri file veloce", "Quick open file")),
        (ActionType.VsCode, "Save", Loc.T("Salva", "Save")), (ActionType.VsCode, "SaveAll", Loc.T("Salva tutto", "Save all")),
        (ActionType.VsCode, "CloseEditor", Loc.T("Chiudi editor", "Close editor")), (ActionType.VsCode, "ReopenEditor", Loc.T("Riapri editor chiuso", "Reopen closed editor")),
        (ActionType.VsCode, "NextEditor", Loc.T("Editor successivo", "Next editor")), (ActionType.VsCode, "PrevEditor", Loc.T("Editor precedente", "Previous editor")),
        (ActionType.VsCode, "SplitEditor", Loc.T("Dividi editor", "Split editor")), (ActionType.VsCode, "Sidebar", Loc.T("Mostra/nascondi barra laterale", "Show/hide sidebar")),
        (ActionType.VsCode, "Explorer", Loc.T("Esplora risorse", "Explorer")), (ActionType.VsCode, "Search", Loc.T("Cerca nei file", "Find in files")),
        (ActionType.VsCode, "Git", Loc.T("Controllo del codice sorgente", "Source control")), (ActionType.VsCode, "DebugView", Loc.T("Vista Esegui e debug", "Run and debug view")),
        (ActionType.VsCode, "Extensions", Loc.T("Estensioni", "Extensions")), (ActionType.VsCode, "Problems", Loc.T("Problemi", "Problems")),
        (ActionType.VsCode, "Terminal", Loc.T("Mostra/nascondi terminale", "Show/hide terminal")), (ActionType.VsCode, "NewTerminal", Loc.T("Nuovo terminale", "New terminal")),
        (ActionType.VsCode, "ZenMode", Loc.T("Modalità Zen", "Zen mode")), (ActionType.VsCode, "GoToSymbol", Loc.T("Vai al simbolo", "Go to symbol")),
        (ActionType.VsCode, "GoToLine", Loc.T("Vai alla riga", "Go to line")), (ActionType.VsCode, "Definition", Loc.T("Vai alla definizione", "Go to definition")),
        (ActionType.VsCode, "Peek", Loc.T("Visualizza definizione", "Peek definition")), (ActionType.VsCode, "References", Loc.T("Trova riferimenti", "Find references")),
        (ActionType.VsCode, "Rename", Loc.T("Rinomina simbolo", "Rename symbol")), (ActionType.VsCode, "Format", Loc.T("Formatta documento", "Format document")),
        (ActionType.VsCode, "Comment", Loc.T("Commenta riga", "Comment line")), (ActionType.VsCode, "QuickFix", Loc.T("Correzione rapida", "Quick fix")),
        (ActionType.VsCode, "Back", Loc.T("Torna indietro", "Go back")), (ActionType.VsCode, "Forward", Loc.T("Vai avanti", "Go forward")),
        (ActionType.VsCode, "Build", Loc.T("Esegui attività di compilazione", "Run build task")), (ActionType.VsCode, "Debug", Loc.T("Avvia debug", "Start debugging")),
        (ActionType.VsCode, "Run", Loc.T("Esegui senza debug", "Run without debugging")), (ActionType.VsCode, "StopDebug", Loc.T("Arresta debug", "Stop debugging")),
        (ActionType.VsCode, "RestartDebug", Loc.T("Riavvia debug", "Restart debugging")), (ActionType.VsCode, "StepOver", Loc.T("Esegui istruzione/routine", "Step over")),
        (ActionType.VsCode, "StepInto", Loc.T("Esegui istruzione", "Step into")), (ActionType.VsCode, "StepOut", Loc.T("Esci da istruzione/routine", "Step out")),
        (ActionType.VsCode, "Breakpoint", Loc.T("Attiva/disattiva punto di interruzione", "Toggle breakpoint")),
        (ActionType.VisualStudio, "Build", Loc.T("Compila soluzione", "Build solution")), (ActionType.VisualStudio, "Rebuild", Loc.T("Ricompila soluzione", "Rebuild solution")),
        (ActionType.VisualStudio, "Clean", Loc.T("Pulisci soluzione", "Clean solution")), (ActionType.VisualStudio, "CancelBuild", Loc.T("Annulla compilazione", "Cancel build")),
        (ActionType.VisualStudio, "Debug", Loc.T("Avvia debug", "Start debugging")), (ActionType.VisualStudio, "Run", Loc.T("Avvia senza debug", "Start without debugging")),
        (ActionType.VisualStudio, "StopDebug", Loc.T("Arresta debug", "Stop debugging")), (ActionType.VisualStudio, "RestartDebug", Loc.T("Riavvia debug", "Restart debugging")),
        (ActionType.VisualStudio, "StepOver", Loc.T("Esegui istruzione/routine", "Step over")), (ActionType.VisualStudio, "StepInto", Loc.T("Esegui istruzione", "Step into")),
        (ActionType.VisualStudio, "StepOut", Loc.T("Esci da istruzione/routine", "Step out")), (ActionType.VisualStudio, "Breakpoint", Loc.T("Attiva/disattiva punto di interruzione", "Toggle breakpoint")),
        (ActionType.VisualStudio, "RunToCursor", Loc.T("Esegui fino al cursore", "Run to cursor")), (ActionType.VisualStudio, "HotReload", Loc.T("Ricaricamento rapido", "Hot reload")),
        (ActionType.VisualStudio, "Attach", Loc.T("Connetti a processo", "Attach to process")),
        (ActionType.VisualStudio, "Comment", Loc.T("Commenta selezione", "Comment selection")), (ActionType.VisualStudio, "Uncomment", Loc.T("Rimuovi commento", "Uncomment")),
        (ActionType.VisualStudio, "Format", Loc.T("Formatta documento", "Format document")), (ActionType.VisualStudio, "FormatSelection", Loc.T("Formatta selezione", "Format selection")),
        (ActionType.VisualStudio, "Rename", Loc.T("Rinomina", "Rename")), (ActionType.VisualStudio, "Definition", Loc.T("Vai alla definizione", "Go to definition")),
        (ActionType.VisualStudio, "Peek", Loc.T("Visualizza definizione", "Peek definition")), (ActionType.VisualStudio, "References", Loc.T("Trova tutti i riferimenti", "Find all references")),
        (ActionType.VisualStudio, "GoToAll", Loc.T("Vai a tutto", "Go to all")), (ActionType.VisualStudio, "QuickActions", Loc.T("Azioni rapide", "Quick actions")),
        (ActionType.VisualStudio, "Back", Loc.T("Torna indietro", "Go back")), (ActionType.VisualStudio, "Forward", Loc.T("Vai avanti", "Go forward")),
        (ActionType.VisualStudio, "Save", Loc.T("Salva", "Save")), (ActionType.VisualStudio, "SaveAll", Loc.T("Salva tutto", "Save all")),
        (ActionType.VisualStudio, "CloseDoc", Loc.T("Chiudi documento", "Close document")), (ActionType.VisualStudio, "SolutionExplorer", Loc.T("Esplora soluzioni", "Solution Explorer")),
        (ActionType.VisualStudio, "ErrorList", Loc.T("Elenco errori", "Error list")), (ActionType.VisualStudio, "Output", "Output"),
        (ActionType.VisualStudio, "Terminal", Loc.T("Terminale", "Terminal")), (ActionType.VisualStudio, "Git", Loc.T("Modifiche Git", "Git changes")),
        (ActionType.VisualStudio, "FindInFiles", Loc.T("Cerca nei file", "Find in files")), (ActionType.VisualStudio, "Search", Loc.T("Ricerca funzionalità", "Feature search")),
        (ActionType.VisualStudio, "TestExplorer", Loc.T("Esplora test", "Test Explorer")), (ActionType.VisualStudio, "RunAllTests", Loc.T("Esegui tutti i test", "Run all tests")),
        (ActionType.NotepadPP, "New", Loc.T("Nuovo", "New")), (ActionType.NotepadPP, "Open", Loc.T("Apri", "Open")), (ActionType.NotepadPP, "Save", Loc.T("Salva", "Save")),
        (ActionType.NotepadPP, "SaveAll", Loc.T("Salva tutto", "Save all")), (ActionType.NotepadPP, "Close", Loc.T("Chiudi", "Close")),
        (ActionType.NotepadPP, "CloseAll", Loc.T("Chiudi tutto", "Close all")), (ActionType.NotepadPP, "Reopen", Loc.T("Riapri file chiuso", "Reopen closed file")),
        (ActionType.NotepadPP, "NextTab", Loc.T("Scheda successiva", "Next tab")), (ActionType.NotepadPP, "PrevTab", Loc.T("Scheda precedente", "Previous tab")),
        (ActionType.NotepadPP, "Find", Loc.T("Trova", "Find")), (ActionType.NotepadPP, "Replace", Loc.T("Sostituisci", "Replace")),
        (ActionType.NotepadPP, "FindInFiles", Loc.T("Cerca nei file", "Find in files")), (ActionType.NotepadPP, "FindNext", Loc.T("Trova successivo", "Find next")),
        (ActionType.NotepadPP, "FindPrev", Loc.T("Trova precedente", "Find previous")), (ActionType.NotepadPP, "GoToLine", Loc.T("Vai alla riga", "Go to line")),
        (ActionType.NotepadPP, "Bookmark", Loc.T("Attiva/disattiva segnalibro", "Toggle bookmark")), (ActionType.NotepadPP, "NextBookmark", Loc.T("Segnalibro successivo", "Next bookmark")),
        (ActionType.NotepadPP, "PrevBookmark", Loc.T("Segnalibro precedente", "Previous bookmark")), (ActionType.NotepadPP, "Duplicate", Loc.T("Duplica riga", "Duplicate line")),
        (ActionType.NotepadPP, "DeleteLine", Loc.T("Elimina riga", "Delete row")), (ActionType.NotepadPP, "LineUp", Loc.T("Sposta riga su", "Move line up")),
        (ActionType.NotepadPP, "LineDown", Loc.T("Sposta riga giù", "Move line down")), (ActionType.NotepadPP, "JoinLines", Loc.T("Unisci righe", "Join lines")),
        (ActionType.NotepadPP, "Upper", Loc.T("MAIUSCOLO", "UPPERCASE")), (ActionType.NotepadPP, "Lower", Loc.T("minuscolo", "lowercase")),
        (ActionType.NotepadPP, "Comment", Loc.T("Commenta/decommenta riga", "Toggle line comment")), (ActionType.NotepadPP, "BlockComment", Loc.T("Commento a blocco", "Block comment")),
        (ActionType.NotepadPP, "BlockUncomment", Loc.T("Rimuovi commento a blocco", "Remove block comment")), (ActionType.NotepadPP, "ColumnEditor", Loc.T("Editor di colonna", "Column editor")),
        (ActionType.NotepadPP, "FoldAll", Loc.T("Comprimi tutto", "Collapse all")), (ActionType.NotepadPP, "UnfoldAll", Loc.T("Espandi tutto", "Expand all")),
        (ActionType.NotepadPP, "ZoomIn", "Zoom +"), (ActionType.NotepadPP, "ZoomOut", "Zoom -"),
        (ActionType.NotepadPP, "ZoomReset", "Zoom 100%"), (ActionType.NotepadPP, "MacroRecord", Loc.T("Registra/ferma macro", "Record/stop macro")),
        (ActionType.NotepadPP, "MacroPlay", Loc.T("Esegui macro", "Play macro")), (ActionType.NotepadPP, "Run", Loc.T("Esegui...", "Run...")),
        (ActionType.NotepadPP, "FullScreen", Loc.T("Schermo intero", "Full screen")), (ActionType.NotepadPP, "Distraction", Loc.T("Senza distrazioni (post-it)", "Distraction free (post-it)")),
        (ActionType.Word, "Bold", Loc.T("Grassetto", "Bold")), (ActionType.Word, "Italic", Loc.T("Corsivo", "Italic")), (ActionType.Word, "Underline", Loc.T("Sottolineato", "Underline")),
        (ActionType.Word, "Strikethrough", Loc.T("Barrato", "Strikethrough")), (ActionType.Word, "Subscript", Loc.T("Pedice", "Subscript")), (ActionType.Word, "Superscript", Loc.T("Apice", "Superscript")),
        (ActionType.Word, "FontBigger", Loc.T("Ingrandisci carattere", "Increase font size")), (ActionType.Word, "FontSmaller", Loc.T("Riduci carattere", "Decrease font size")),
        (ActionType.Word, "Highlight", Loc.T("Evidenzia", "Highlight")), (ActionType.Word, "ChangeCase", Loc.T("Maiuscole/minuscole", "Change case")),
        (ActionType.Word, "ClearFormatting", Loc.T("Cancella formattazione", "Clear formatting")), (ActionType.Word, "FormatPainter", Loc.T("Copia formato", "Format painter")),
        (ActionType.Word, "AlignLeft", Loc.T("Allinea a sinistra", "Align left")), (ActionType.Word, "AlignCenter", Loc.T("Centra", "Center")),
        (ActionType.Word, "AlignRight", Loc.T("Allinea a destra", "Align right")), (ActionType.Word, "AlignJustify", Loc.T("Giustifica", "Justify")),
        (ActionType.Word, "Bullets", Loc.T("Elenco puntato", "Bulleted list")), (ActionType.Word, "Numbering", Loc.T("Elenco numerato", "Numbered list")),
        (ActionType.Word, "IndentMore", Loc.T("Aumenta rientro", "Increase indent")), (ActionType.Word, "IndentLess", Loc.T("Riduci rientro", "Decrease indent")),
        (ActionType.Word, "Heading1", Loc.T("Titolo 1", "Heading 1")), (ActionType.Word, "Heading2", Loc.T("Titolo 2", "Heading 2")), (ActionType.Word, "Heading3", Loc.T("Titolo 3", "Heading 3")),
        (ActionType.Word, "Normal", Loc.T("Stile Normale", "Normal style")), (ActionType.Word, "ParagraphMarks", Loc.T("Mostra tutto (¶)", "Show all (¶)")),
        (ActionType.Word, "PageBreakInsertWord", Loc.T("Interruzione di pagina", "Page break")), (ActionType.Word, "PictureInsertFromFile", Loc.T("Inserisci immagine", "Insert picture")),
        (ActionType.Word, "HyperlinkInsert", Loc.T("Collegamento", "Hyperlink")), (ActionType.Word, "FindDialog", Loc.T("Trova", "Find")),
        (ActionType.Word, "ReplaceDialog", Loc.T("Sostituisci", "Replace")), (ActionType.Word, "SpellingAndGrammar", Loc.T("Ortografia e grammatica", "Spelling and grammar")),
        (ActionType.Word, "WordCount", Loc.T("Conteggio parole", "Word count")), (ActionType.Word, "ReviewTrackChanges", Loc.T("Revisioni (attiva/disattiva)", "Track changes (on/off)")),
        (ActionType.Word, "ReviewNewComment", Loc.T("Nuovo commento", "New comment")), (ActionType.Word, "PasteTextOnly", Loc.T("Incolla solo testo", "Paste text only")),
        (ActionType.Word, "FileSave", Loc.T("Salva", "Save")), (ActionType.Word, "FileSaveAs", Loc.T("Salva con nome", "Save as")),
        (ActionType.Word, "FilePrintPreview", Loc.T("Anteprima di stampa", "Print preview")), (ActionType.Word, "FilePrintQuick", Loc.T("Stampa immediata", "Quick print")),
        (ActionType.Word, "Undo", Loc.T("Annulla", "Undo")), (ActionType.Word, "Redo", Loc.T("Ripeti", "Redo")),
        (ActionType.Excel, "AutoSum", Loc.T("Somma automatica", "AutoSum")), (ActionType.Excel, "SortAsc", Loc.T("Ordina crescente", "Sort ascending")),
        (ActionType.Excel, "SortDesc", Loc.T("Ordina decrescente", "Sort descending")), (ActionType.Excel, "Filter", Loc.T("Filtro", "Filter")),
        (ActionType.Excel, "MergeCenter", Loc.T("Unisci e centra", "Merge and center")), (ActionType.Excel, "WrapText", Loc.T("Testo a capo", "Wrap text")),
        (ActionType.Excel, "AccountingFormat", Loc.T("Formato contabilità", "Accounting format")), (ActionType.Excel, "PercentStyle", Loc.T("Percentuale", "Percent")),
        (ActionType.Excel, "CommaStyle", Loc.T("Separatore delle migliaia", "Thousands separator")), (ActionType.Excel, "DecimalsIncrease", Loc.T("Aumenta decimali", "Increase decimals")),
        (ActionType.Excel, "DecimalsDecrease", Loc.T("Diminuisci decimali", "Decrease decimals")), (ActionType.Excel, "FreezePanes", Loc.T("Blocca/sblocca riquadri", "Freeze/unfreeze panes")),
        (ActionType.Excel, "TableInsertExcel", Loc.T("Formatta come tabella", "Format as table")), (ActionType.Excel, "PivotTableInsert", Loc.T("Tabella pivot", "PivotTable")),
        (ActionType.Excel, "BordersAll", Loc.T("Tutti i bordi", "All borders")), (ActionType.Excel, "FormatPainter", Loc.T("Copia formato", "Format painter")),
        (ActionType.Excel, "ClearFormats", Loc.T("Cancella formati", "Clear formats")), (ActionType.Excel, "Bold", Loc.T("Grassetto", "Bold")),
        (ActionType.Excel, "Italic", Loc.T("Corsivo", "Italic")), (ActionType.Excel, "Underline", Loc.T("Sottolineato", "Underline")),
        (ActionType.Excel, "AlignLeft", Loc.T("Allinea a sinistra", "Align left")), (ActionType.Excel, "AlignCenter", Loc.T("Centra", "Center")),
        (ActionType.Excel, "AlignRight", Loc.T("Allinea a destra", "Align right")), (ActionType.Excel, "SheetRowsInsert", Loc.T("Inserisci riga", "Insert row")),
        (ActionType.Excel, "SheetColumnsInsert", Loc.T("Inserisci colonna", "Insert column")), (ActionType.Excel, "SheetRowsDelete", Loc.T("Elimina riga", "Delete row")),
        (ActionType.Excel, "SheetColumnsDelete", Loc.T("Elimina colonna", "Delete column")), (ActionType.Excel, "FillDown", Loc.T("Riempi in basso", "Fill down")),
        (ActionType.Excel, "FillRight", Loc.T("Riempi a destra", "Fill right")), (ActionType.Excel, "AutoFit", Loc.T("Adatta larghezza colonne", "AutoFit column width")),
        (ActionType.Excel, "PasteValues", Loc.T("Incolla valori", "Paste values")), (ActionType.Excel, "FunctionWizard", Loc.T("Inserisci funzione", "Insert function")),
        (ActionType.Excel, "CalculateNow", Loc.T("Ricalcola", "Recalculate")), (ActionType.Excel, "NewSheet", Loc.T("Nuovo foglio", "New sheet")),
        (ActionType.Excel, "FileSave", Loc.T("Salva", "Save")), (ActionType.Excel, "Undo", Loc.T("Annulla", "Undo")), (ActionType.Excel, "Redo", Loc.T("Ripeti", "Redo")),
        (ActionType.Eclipse, "Save", Loc.T("Salva", "Save")), (ActionType.Eclipse, "SaveAll", Loc.T("Salva tutto", "Save all")), (ActionType.Eclipse, "Close", Loc.T("Chiudi editor", "Close editor")),
        (ActionType.Eclipse, "CloseAll", Loc.T("Chiudi tutti gli editor", "Close all editors")), (ActionType.Eclipse, "OpenResource", Loc.T("Apri risorsa", "Open resource")),
        (ActionType.Eclipse, "OpenType", Loc.T("Apri tipo", "Open type")), (ActionType.Eclipse, "QuickAccess", Loc.T("Accesso rapido", "Quick access")),
        (ActionType.Eclipse, "QuickOutline", Loc.T("Struttura rapida", "Quick outline")), (ActionType.Eclipse, "Search", Loc.T("Cerca", "Search")),
        (ActionType.Eclipse, "Find", Loc.T("Trova/sostituisci", "Find/replace")), (ActionType.Eclipse, "GoToLine", Loc.T("Vai alla riga", "Go to line")),
        (ActionType.Eclipse, "Format", Loc.T("Formatta", "Format")), (ActionType.Eclipse, "OrganizeImports", Loc.T("Organizza import", "Organize imports")),
        (ActionType.Eclipse, "Comment", Loc.T("Commenta/decommenta", "Toggle comment")), (ActionType.Eclipse, "ContentAssist", Loc.T("Completamento", "Content assist")),
        (ActionType.Eclipse, "QuickFix", Loc.T("Correzione rapida", "Quick fix")), (ActionType.Eclipse, "Rename", Loc.T("Rinomina", "Rename")),
        (ActionType.Eclipse, "Declaration", Loc.T("Apri dichiarazione", "Open declaration")), (ActionType.Eclipse, "CallHierarchy", Loc.T("Gerarchia delle chiamate", "Call hierarchy")),
        (ActionType.Eclipse, "TypeHierarchy", Loc.T("Gerarchia dei tipi", "Type hierarchy")), (ActionType.Eclipse, "References", Loc.T("Riferimenti nell'area di lavoro", "References in workspace")),
        (ActionType.Eclipse, "Back", Loc.T("Indietro", "Back")), (ActionType.Eclipse, "Forward", Loc.T("Avanti", "Forward")), (ActionType.Eclipse, "LastEdit", Loc.T("Ultima modifica", "Last edit")),
        (ActionType.Eclipse, "NextEditor", Loc.T("Editor successivo", "Next editor")), (ActionType.Eclipse, "Maximize", Loc.T("Ingrandisci/riduci editor", "Maximize/restore editor")),
        (ActionType.Eclipse, "DuplicateLine", Loc.T("Duplica riga", "Duplicate line")), (ActionType.Eclipse, "DeleteLine", Loc.T("Elimina riga", "Delete row")),
        (ActionType.Eclipse, "LineUp", Loc.T("Sposta riga su", "Move line up")), (ActionType.Eclipse, "LineDown", Loc.T("Sposta riga giù", "Move line down")),
        (ActionType.Eclipse, "Build", Loc.T("Compila tutto", "Build all")), (ActionType.Eclipse, "Run", Loc.T("Esegui", "Run")), (ActionType.Eclipse, "Debug", "Debug"),
        (ActionType.Eclipse, "Terminate", Loc.T("Termina", "Terminate")), (ActionType.Eclipse, "Resume", Loc.T("Riprendi", "Resume")), (ActionType.Eclipse, "StepOver", Loc.T("Passo", "Step over")),
        (ActionType.Eclipse, "StepInto", Loc.T("Entra", "Step into")), (ActionType.Eclipse, "StepReturn", Loc.T("Esci", "Step return")),
        (ActionType.Eclipse, "Breakpoint", Loc.T("Attiva/disattiva breakpoint", "Toggle breakpoint")), (ActionType.Eclipse, "RunToLine", Loc.T("Esegui fino alla riga", "Run to line")),
        (ActionType.Eclipse, "Problems", Loc.T("Vista Problemi", "Problems view")), (ActionType.Eclipse, "Console", Loc.T("Vista Console", "Console view")),
        (ActionType.Eclipse, "ProjectExplorer", Loc.T("Esplora progetti", "Project explorer")),
        (ActionType.Outlook, "NewMail", Loc.T("Nuovo messaggio", "New message")), (ActionType.Outlook, "Reply", Loc.T("Rispondi", "Reply")),
        (ActionType.Outlook, "ReplyAll", Loc.T("Rispondi a tutti", "Reply all")), (ActionType.Outlook, "Forward", Loc.T("Inoltra", "Forward")),
        (ActionType.Outlook, "Send", Loc.T("Invia (nel messaggio)", "Send (in the message)")), (ActionType.Outlook, "Delete", Loc.T("Elimina", "Delete")),
        (ActionType.Outlook, "Archive", Loc.T("Archivia", "Archive")), (ActionType.Outlook, "Move", Loc.T("Sposta in cartella", "Move to folder")),
        (ActionType.Outlook, "MarkRead", Loc.T("Segna come letto", "Mark as read")), (ActionType.Outlook, "MarkUnread", Loc.T("Segna come da leggere", "Mark as unread")),
        (ActionType.Outlook, "Flag", Loc.T("Contrassegna", "Flag")), (ActionType.Outlook, "Ignore", Loc.T("Ignora conversazione", "Ignore conversation")),
        (ActionType.Outlook, "Search", Loc.T("Cerca", "Search")), (ActionType.Outlook, "NextItem", Loc.T("Elemento successivo", "Next item")),
        (ActionType.Outlook, "PrevItem", Loc.T("Elemento precedente", "Previous item")), (ActionType.Outlook, "SendReceive", Loc.T("Invia/ricevi", "Send/receive")),
        (ActionType.Outlook, "Mail", Loc.T("Posta", "Mail")), (ActionType.Outlook, "Calendar", Loc.T("Calendario", "Calendar")),
        (ActionType.Outlook, "Contacts", Loc.T("Contatti", "Contacts")), (ActionType.Outlook, "Tasks", Loc.T("Attività", "Tasks")),
        (ActionType.Outlook, "NewAppointment", Loc.T("Nuovo appuntamento", "New appointment")), (ActionType.Outlook, "NewMeeting", Loc.T("Nuova riunione", "New meeting")),
        (ActionType.Outlook, "NewContact", Loc.T("Nuovo contatto", "New contact")), (ActionType.Outlook, "NewTask", Loc.T("Nuova attività", "New task")),
        (ActionType.Outlook, "AddressBook", Loc.T("Rubrica", "Address book")), (ActionType.Outlook, "Print", Loc.T("Stampa", "Print")),
        (ActionType.Outlook, "Close", Loc.T("Chiudi messaggio", "Close message")),
        (ActionType.Explorer, "Back", Loc.T("Indietro", "Back")), (ActionType.Explorer, "Forward", Loc.T("Avanti", "Forward")), (ActionType.Explorer, "Up", Loc.T("Cartella superiore", "Parent folder")),
        (ActionType.Explorer, "Refresh", Loc.T("Aggiorna", "Refresh")), (ActionType.Explorer, "Address", Loc.T("Barra degli indirizzi", "Address bar")),
        (ActionType.Explorer, "Search", Loc.T("Cerca", "Search")), (ActionType.Explorer, "NewFolder", Loc.T("Nuova cartella", "New folder")),
        (ActionType.Explorer, "Rename", Loc.T("Rinomina", "Rename")), (ActionType.Explorer, "Delete", Loc.T("Elimina (nel Cestino)", "Delete (to Recycle Bin)")),
        (ActionType.Explorer, "Properties", Loc.T("Proprietà", "Properties")), (ActionType.Explorer, "CopyPath", Loc.T("Copia percorso", "Copy path")),
        (ActionType.Explorer, "SelectAll", Loc.T("Seleziona tutto", "Select all")), (ActionType.Explorer, "NewWindow", Loc.T("Nuova finestra", "New window")),
        (ActionType.Explorer, "NewTab", Loc.T("Nuova scheda", "New tab")), (ActionType.Explorer, "CloseTab", Loc.T("Chiudi scheda", "Close tab")),
        (ActionType.Explorer, "PreviewPane", Loc.T("Riquadro di anteprima", "Preview pane")), (ActionType.Explorer, "DetailsPane", Loc.T("Riquadro dei dettagli", "Details pane")),
        (ActionType.Explorer, "ViewDetails", Loc.T("Visualizza: dettagli", "View: details")), (ActionType.Explorer, "ViewList", Loc.T("Visualizza: elenco", "View: list")),
        (ActionType.Explorer, "ViewIcons", Loc.T("Visualizza: icone grandi", "View: large icons")), (ActionType.Explorer, "ToggleHidden", Loc.T("Mostra/nascondi file nascosti", "Show/hide hidden files")),
        (ActionType.Explorer, "TerminalHere", Loc.T("Apri il terminale qui", "Open terminal here")), (ActionType.Explorer, "VsCodeHere", Loc.T("Apri VS Code qui", "Open VS Code here")),
        (ActionType.Terminal, "NewTab", Loc.T("Nuova scheda", "New tab")), (ActionType.Terminal, "CloseTab", Loc.T("Chiudi scheda/riquadro", "Close tab/pane")),
        (ActionType.Terminal, "NextTab", Loc.T("Scheda successiva", "Next tab")), (ActionType.Terminal, "PrevTab", Loc.T("Scheda precedente", "Previous tab")),
        (ActionType.Terminal, "Split", Loc.T("Dividi riquadro", "Split pane")), (ActionType.Terminal, "SplitH", Loc.T("Dividi in orizzontale", "Split horizontally")),
        (ActionType.Terminal, "SplitV", Loc.T("Dividi in verticale", "Split vertically")), (ActionType.Terminal, "FocusLeft", Loc.T("Riquadro a sinistra", "Pane left")),
        (ActionType.Terminal, "FocusRight", Loc.T("Riquadro a destra", "Pane right")), (ActionType.Terminal, "FocusUp", Loc.T("Riquadro sopra", "Pane above")),
        (ActionType.Terminal, "FocusDown", Loc.T("Riquadro sotto", "Pane below")), (ActionType.Terminal, "Copy", Loc.T("Copia", "Copy")),
        (ActionType.Terminal, "Paste", Loc.T("Incolla", "Paste")), (ActionType.Terminal, "Find", Loc.T("Cerca", "Search")),
        (ActionType.Terminal, "Palette", Loc.T("Riga di comando del Terminale", "Terminal command line")), (ActionType.Terminal, "Settings", Loc.T("Impostazioni", "Settings")),
        (ActionType.Terminal, "ZoomIn", Loc.T("Carattere più grande", "Larger font")), (ActionType.Terminal, "ZoomOut", Loc.T("Carattere più piccolo", "Smaller font")),
        (ActionType.Terminal, "ZoomReset", Loc.T("Carattere normale", "Normal font size")), (ActionType.Terminal, "Interrupt", Loc.T("Interrompi (Ctrl+C)", "Interrupt (Ctrl+C)")),
        (ActionType.Terminal, "Clear", Loc.T("Pulisci lo schermo (cls)", "Clear screen (cls)")), (ActionType.Terminal, "PrevCommand", Loc.T("Comando precedente", "Previous command")),
        (ActionType.Terminal, "RunLast", Loc.T("Riesegui l'ultimo comando", "Rerun last command")), (ActionType.Terminal, "ScrollUp", Loc.T("Scorri su", "Scroll up")),
        (ActionType.Terminal, "ScrollDown", Loc.T("Scorri giù", "Scroll down")), (ActionType.Terminal, "FullScreen", Loc.T("Schermo intero", "Full screen")),
        (ActionType.Terminal, "Exit", Loc.T("Esci (exit)", "Exit")),
        (ActionType.Vlc, "PlayPause", Loc.T("Play / Pausa", "Play / Pause")), (ActionType.Vlc, "Stop", "Stop"), (ActionType.Vlc, "Next", Loc.T("Successivo", "Next")),
        (ActionType.Vlc, "Prev", Loc.T("Precedente", "Previous")), (ActionType.Vlc, "FullScreen", Loc.T("Schermo intero", "Full screen")), (ActionType.Vlc, "Mute", Loc.T("Muto", "Mute")),
        (ActionType.Vlc, "VolumeUp", "Volume +"), (ActionType.Vlc, "VolumeDown", "Volume -"),
        (ActionType.Vlc, "Back3", Loc.T("Indietro 3 s", "Back 3 s")), (ActionType.Vlc, "Forward3", Loc.T("Avanti 3 s", "Forward 3 s")),
        (ActionType.Vlc, "Back10", Loc.T("Indietro 10 s", "Back 10 s")), (ActionType.Vlc, "Forward10", Loc.T("Avanti 10 s", "Forward 10 s")),
        (ActionType.Vlc, "Back60", Loc.T("Indietro 1 min", "Back 1 min")), (ActionType.Vlc, "Forward60", Loc.T("Avanti 1 min", "Forward 1 min")),
        (ActionType.Vlc, "Faster", Loc.T("Più veloce", "Faster")), (ActionType.Vlc, "Slower", Loc.T("Più lento", "Slower")), (ActionType.Vlc, "Frame", Loc.T("Fotogramma successivo", "Next frame")),
        (ActionType.Vlc, "Subtitles", Loc.T("Sottotitoli (cambia)", "Subtitles (cycle)")), (ActionType.Vlc, "AudioTrack", Loc.T("Traccia audio (cambia)", "Audio track (cycle)")),
        (ActionType.Vlc, "Aspect", Loc.T("Proporzioni (cambia)", "Aspect ratio (cycle)")), (ActionType.Vlc, "Snapshot", Loc.T("Istantanea", "Snapshot")),
        (ActionType.Vlc, "Loop", Loc.T("Ripeti", "Loop")), (ActionType.Vlc, "Random", Loc.T("Casuale", "Shuffle")), (ActionType.Vlc, "Open", Loc.T("Apri file", "Open file")),
        (ActionType.Vlc, "Playlist", "Playlist"),
        (ActionType.Teams, "Mute", Loc.T("Microfono (attiva/disattiva)", "Microphone (on/off)")), (ActionType.Teams, "Camera", Loc.T("Videocamera (attiva/disattiva)", "Camera (on/off)")),
        (ActionType.Teams, "Hand", Loc.T("Alza/abbassa la mano", "Raise/lower hand")), (ActionType.Teams, "Share", Loc.T("Condividi schermo", "Share screen")),
        (ActionType.Teams, "Leave", Loc.T("Esci dalla riunione", "Leave meeting")), (ActionType.Teams, "AcceptVideo", Loc.T("Accetta con video", "Accept with video")),
        (ActionType.Teams, "AcceptAudio", Loc.T("Accetta con audio", "Accept with audio")), (ActionType.Teams, "Decline", Loc.T("Rifiuta chiamata", "Decline call")),
        (ActionType.Teams, "Activity", Loc.T("Attività", "Activity")), (ActionType.Teams, "Chat", "Chat"), (ActionType.Teams, "TeamsView", "Teams"),
        (ActionType.Teams, "Calendar", Loc.T("Calendario", "Calendar")), (ActionType.Teams, "Calls", Loc.T("Chiamate", "Calls")), (ActionType.Teams, "Files", Loc.T("File", "Files")),
        (ActionType.Teams, "Shortcuts", Loc.T("Elenco scorciatoie", "Shortcut list")),
        (ActionType.Meet, "Mute", Loc.T("Microfono (attiva/disattiva)", "Microphone (on/off)")), (ActionType.Meet, "Camera", Loc.T("Videocamera (attiva/disattiva)", "Camera (on/off)")),
        (ActionType.Meet, "Hand", Loc.T("Alza/abbassa la mano", "Raise/lower hand")), (ActionType.Meet, "Chat", "Chat"),
        (ActionType.Meet, "Captions", Loc.T("Sottotitoli", "Subtitles")), (ActionType.Meet, "Leave", Loc.T("Esci (chiude la scheda)", "Leave (closes the tab)")),
        (ActionType.PowerPoint, "SlideShowFromBeginning", Loc.T("Presentazione dall'inizio", "Slide show from beginning")),
        (ActionType.PowerPoint, "SlideShowFromCurrent", Loc.T("Presentazione dalla diapositiva corrente", "Slide show from current slide")),
        (ActionType.PowerPoint, "ShowNext", Loc.T("Presentazione: avanti", "Slide show: next")), (ActionType.PowerPoint, "ShowPrev", Loc.T("Presentazione: indietro", "Slide show: previous")),
        (ActionType.PowerPoint, "ShowFirst", Loc.T("Presentazione: prima diapositiva", "Slide show: first slide")), (ActionType.PowerPoint, "ShowLast", Loc.T("Presentazione: ultima diapositiva", "Slide show: last slide")),
        (ActionType.PowerPoint, "ShowBlack", Loc.T("Presentazione: schermo nero", "Slide show: black screen")), (ActionType.PowerPoint, "ShowWhite", Loc.T("Presentazione: schermo bianco", "Slide show: white screen")),
        (ActionType.PowerPoint, "ShowPen", Loc.T("Presentazione: penna/freccia", "Slide show: pen/arrow")), (ActionType.PowerPoint, "ShowEnd", Loc.T("Termina la presentazione", "End slide show")),
        (ActionType.PowerPoint, "SlideNew", Loc.T("Nuova diapositiva", "New slide")), (ActionType.PowerPoint, "DuplicateSelectedSlides", Loc.T("Duplica diapositiva", "Duplicate slide")),
        (ActionType.PowerPoint, "SlideHide", Loc.T("Nascondi diapositiva", "Hide slide")), (ActionType.PowerPoint, "SlideReset", Loc.T("Reimposta diapositiva", "Reset slide")),
        (ActionType.PowerPoint, "TextBoxInsert", Loc.T("Casella di testo", "Text box")), (ActionType.PowerPoint, "PictureInsertFromFile", Loc.T("Inserisci immagine", "Insert picture")),
        (ActionType.PowerPoint, "Bold", Loc.T("Grassetto", "Bold")), (ActionType.PowerPoint, "Italic", Loc.T("Corsivo", "Italic")), (ActionType.PowerPoint, "Underline", Loc.T("Sottolineato", "Underline")),
        (ActionType.PowerPoint, "FontSizeIncrease", Loc.T("Carattere più grande", "Larger font")), (ActionType.PowerPoint, "FontSizeDecrease", Loc.T("Carattere più piccolo", "Smaller font")),
        (ActionType.PowerPoint, "AlignLeft", Loc.T("Allinea a sinistra", "Align left")), (ActionType.PowerPoint, "AlignCenter", Loc.T("Centra", "Center")),
        (ActionType.PowerPoint, "AlignRight", Loc.T("Allinea a destra", "Align right")), (ActionType.PowerPoint, "ClearFormatting", Loc.T("Cancella formattazione", "Clear formatting")),
        (ActionType.PowerPoint, "FormatPainter", Loc.T("Copia formato", "Format painter")), (ActionType.PowerPoint, "ViewSlideSorterView", Loc.T("Sequenza diapositive", "Slide sorter")),
        (ActionType.PowerPoint, "ViewNotesPageView", Loc.T("Pagina note", "Notes page")), (ActionType.PowerPoint, "ReviewNewComment", Loc.T("Nuovo commento", "New comment")),
        (ActionType.PowerPoint, "FileSave", Loc.T("Salva", "Save")), (ActionType.PowerPoint, "Undo", Loc.T("Annulla", "Undo")), (ActionType.PowerPoint, "Redo", Loc.T("Ripeti", "Redo")),
    };

    static readonly string[] TeamsProcesses = { "ms-teams", "Teams" };
    static readonly string[] MeetingWords = { "riunione", "meeting", "chiamata", "call" };

    /// <summary>Teams: scorciatoie ufficiali; prima si porta in primo piano Teams (preferendo la finestra della riunione).</summary>
    static async Task RunTeams(string cmd)
    {
        var keys = cmd switch
        {
            "Mute" => "Ctrl+Shift+M", "Camera" => "Ctrl+Shift+O", "Hand" => "Ctrl+Shift+K", "Share" => "Ctrl+Shift+E",
            "Leave" => "Ctrl+Shift+H", "AcceptVideo" => "Ctrl+Shift+A", "AcceptAudio" => "Ctrl+Shift+S", "Decline" => "Ctrl+Shift+D",
            "Activity" => "Ctrl+1", "Chat" => "Ctrl+2", "TeamsView" => "Ctrl+3", "Calendar" => "Ctrl+4", "Calls" => "Ctrl+5",
            "Files" => "Ctrl+6", "Shortcuts" => "Ctrl+period",
            _ => throw new ArgumentException(cmd),
        };
        var fg = WindowTools.ForegroundProcess();
        if (!TeamsProcesses.Any(p => p.Equals(fg, StringComparison.OrdinalIgnoreCase)))
        {
            if (!WindowTools.FocusWindow((proc, _) => TeamsProcesses.Any(p => p.Equals(proc, StringComparison.OrdinalIgnoreCase)),
                    t => MeetingWords.Any(w => t.Contains(w, StringComparison.OrdinalIgnoreCase))))
            {
                Log.Write(Loc.T("Teams non è aperto", "Teams is not open"));
                return;
            }
            await Task.Delay(250);
        }
        InputSim.SendCombo(keys);
    }

    /// <summary>Google Meet nel browser: scorciatoie ufficiali; prima si porta in primo piano la scheda di Meet (dal titolo).</summary>
    static async Task RunMeet(string cmd)
    {
        var keys = cmd switch
        {
            "Mute" => "Ctrl+D", "Camera" => "Ctrl+E", "Hand" => "Ctrl+Alt+H", "Chat" => "Ctrl+Alt+C", "Captions" => "C",
            "Leave" => "Ctrl+W",
            _ => throw new ArgumentException(cmd),
        };
        static bool IsMeet(string title) => title.StartsWith("Meet", StringComparison.OrdinalIgnoreCase) ||
                                            title.Contains("Google Meet", StringComparison.OrdinalIgnoreCase);
        if (!IsMeet(WindowTools.ForegroundTitle()))
        {
            if (!WindowTools.FocusWindow((_, title) => IsMeet(title)))
            {
                Log.Write(Loc.T("Nessuna finestra di Google Meet (la scheda della riunione deve essere quella visibile)", "No Google Meet window (the meeting tab must be the visible one)"));
                return;
            }
            await Task.Delay(250);
        }
        InputSim.SendCombo(keys);
    }

    /// <summary>Esplora file: "keys:" scorciatoie, "addr:" comando nella barra degli indirizzi (si esegue nella cartella
    /// aperta), "hidden" = alterna i file nascosti (impostazione di Esplora file).</summary>
    static string ExplorerCommand(string cmd) => cmd switch
    {
        "Back" => "keys:Alt+Left", "Forward" => "keys:Alt+Right", "Up" => "keys:Alt+Up", "Refresh" => "keys:F5",
        "Address" => "keys:Ctrl+L", "Search" => "keys:Ctrl+F", "NewFolder" => "keys:Ctrl+Shift+N", "Rename" => "keys:F2",
        "Delete" => "keys:Delete", "Properties" => "keys:Alt+Enter", "CopyPath" => "keys:Ctrl+Shift+C",
        "SelectAll" => "keys:Ctrl+A", "NewWindow" => "keys:Ctrl+N", "NewTab" => "keys:Ctrl+T", "CloseTab" => "keys:Ctrl+W",
        "PreviewPane" => "keys:Alt+P", "DetailsPane" => "keys:Alt+Shift+P", "ViewDetails" => "keys:Ctrl+Shift+6",
        "ViewList" => "keys:Ctrl+Shift+5", "ViewIcons" => "keys:Ctrl+Shift+2", "ToggleHidden" => "hidden",
        "TerminalHere" => "addr:wt -d .", "VsCodeHere" => "addr:code .",
        _ => throw new ArgumentException(cmd),
    };

    static async Task RunExplorer(string cmd)
    {
        var c = ExplorerCommand(cmd);
        if (c.StartsWith("keys:")) { InputSim.SendCombo(c[5..]); return; }
        if (c.StartsWith("addr:"))
        {
            InputSim.SendCombo("Ctrl+L");
            await Task.Delay(200);
            InputSim.TypeText(c[5..]);
            await Task.Delay(100);
            InputSim.SendCombo("Enter");
            return;
        }
        // file nascosti: Hidden = 1 (mostra) / 2 (nascondi), poi si avvisa Esplora file e si aggiorna la vista
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", true);
        if (k == null) return;
        bool shown = (k.GetValue("Hidden") as int? ?? 2) == 1;
        k.SetValue("Hidden", shown ? 2 : 1, Microsoft.Win32.RegistryValueKind.DWord);
        SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
        await Task.Delay(150);
        InputSim.SendCombo("F5");
        Log.Write(shown ? Loc.T("File nascosti: nascosti", "Hidden files: hidden") : Loc.T("File nascosti: visibili", "Hidden files: shown"));
    }

    [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);

    /// <summary>Terminale Windows (scorciatoie predefinite); "type:" scrive un comando nella shell.</summary>
    static string TerminalCommand(string cmd) => cmd switch
    {
        "NewTab" => "keys:Ctrl+Shift+T", "CloseTab" => "keys:Ctrl+Shift+W", "NextTab" => "keys:Ctrl+Tab",
        "PrevTab" => "keys:Ctrl+Shift+Tab", "Split" => "keys:Alt+Shift+D", "SplitH" => "keys:Alt+Shift+minus",
        "SplitV" => "keys:Alt+Shift+plus", "FocusLeft" => "keys:Alt+Left", "FocusRight" => "keys:Alt+Right",
        "FocusUp" => "keys:Alt+Up", "FocusDown" => "keys:Alt+Down", "Copy" => "keys:Ctrl+Shift+C", "Paste" => "keys:Ctrl+Shift+V",
        "Find" => "keys:Ctrl+Shift+F", "Palette" => "keys:Ctrl+Shift+P", "Settings" => "keys:Ctrl+comma",
        "ZoomIn" => "keys:Ctrl+add", "ZoomOut" => "keys:Ctrl+subtract", "ZoomReset" => "keys:Ctrl+0",
        "Interrupt" => "keys:Ctrl+C", "Clear" => "type:cls\n", "PrevCommand" => "keys:Up", "RunLast" => "keys:Up Enter",
        "ScrollUp" => "keys:Ctrl+Shift+PageUp", "ScrollDown" => "keys:Ctrl+Shift+PageDown", "FullScreen" => "keys:F11",
        "Exit" => "type:exit\n",
        _ => throw new ArgumentException(cmd),
    };

    /// <summary>Scorciatoie predefinite di VLC (la finestra di VLC deve essere in primo piano).</summary>
    static string VlcKeys(string cmd) => cmd switch
    {
        "PlayPause" => "Space", "Stop" => "S", "Next" => "N", "Prev" => "P", "FullScreen" => "F", "Mute" => "M",
        "VolumeUp" => "Ctrl+Up", "VolumeDown" => "Ctrl+Down", "Back3" => "Shift+Left", "Forward3" => "Shift+Right",
        "Back10" => "Alt+Left", "Forward10" => "Alt+Right", "Back60" => "Ctrl+Left", "Forward60" => "Ctrl+Right",
        "Faster" => "plus", "Slower" => "minus", "Frame" => "E", "Subtitles" => "V", "AudioTrack" => "B", "Aspect" => "A",
        "Snapshot" => "Shift+S", "Loop" => "L", "Random" => "R", "Open" => "Ctrl+O", "Playlist" => "Ctrl+L",
        _ => throw new ArgumentException(cmd),
    };

    /// <summary>Scorciatoie standard di Outlook (uguali nel nuovo Outlook e in Outlook classico, anche in italiano).</summary>
    static string OutlookKeys(string cmd) => cmd switch
    {
        "NewMail" => "Ctrl+N", "Reply" => "Ctrl+R", "ReplyAll" => "Ctrl+Shift+R", "Forward" => "Ctrl+F",
        "Send" => "Ctrl+Enter", "Delete" => "Delete", "Archive" => "Backspace", "Move" => "Ctrl+Shift+V",
        "MarkRead" => "Ctrl+Q", "MarkUnread" => "Ctrl+U", "Flag" => "Insert", "Ignore" => "Ctrl+Delete",
        "Search" => "Ctrl+E", "NextItem" => "Ctrl+period", "PrevItem" => "Ctrl+comma", "SendReceive" => "F9",
        "Mail" => "Ctrl+1", "Calendar" => "Ctrl+2", "Contacts" => "Ctrl+3", "Tasks" => "Ctrl+4",
        "NewAppointment" => "Ctrl+Shift+A", "NewMeeting" => "Ctrl+Shift+Q", "NewContact" => "Ctrl+Shift+C",
        "NewTask" => "Ctrl+Shift+K", "AddressBook" => "Ctrl+Shift+B", "Print" => "Ctrl+P", "Close" => "Esc",
        _ => throw new ArgumentException(cmd),
    };

    /// <summary>Scorciatoie predefinite di Eclipse (uguali in tutte le lingue); "quick:" = Accesso rapido (Ctrl+3) con il
    /// nome inglese della vista. Commento con Ctrl+Shift+C: Ctrl+/ dipende dal layout della tastiera.</summary>
    static string EclipseCommand(string cmd) => cmd switch
    {
        "Save" => "keys:Ctrl+S", "SaveAll" => "keys:Ctrl+Shift+S", "Close" => "keys:Ctrl+W", "CloseAll" => "keys:Ctrl+Shift+W",
        "OpenResource" => "keys:Ctrl+Shift+R", "OpenType" => "keys:Ctrl+Shift+T", "QuickAccess" => "keys:Ctrl+3",
        "QuickOutline" => "keys:Ctrl+O", "Search" => "keys:Ctrl+H", "Find" => "keys:Ctrl+F", "GoToLine" => "keys:Ctrl+L",
        "Format" => "keys:Ctrl+Shift+F", "OrganizeImports" => "keys:Ctrl+Shift+O", "Comment" => "keys:Ctrl+Shift+C",
        "ContentAssist" => "keys:Ctrl+Space", "QuickFix" => "keys:Ctrl+1", "Rename" => "keys:Alt+Shift+R",
        "Declaration" => "keys:F3", "CallHierarchy" => "keys:Ctrl+Alt+H", "TypeHierarchy" => "keys:F4",
        "References" => "keys:Ctrl+Shift+G", "Back" => "keys:Alt+Left", "Forward" => "keys:Alt+Right", "LastEdit" => "keys:Ctrl+Q",
        "NextEditor" => "keys:Ctrl+F6", "Maximize" => "keys:Ctrl+M", "DuplicateLine" => "keys:Ctrl+Alt+Down",
        "DeleteLine" => "keys:Ctrl+D", "LineUp" => "keys:Alt+Up", "LineDown" => "keys:Alt+Down",
        "Build" => "keys:Ctrl+B", "Run" => "keys:Ctrl+F11", "Debug" => "keys:F11", "Terminate" => "keys:Ctrl+F2",
        "Resume" => "keys:F8", "StepOver" => "keys:F6", "StepInto" => "keys:F5", "StepReturn" => "keys:F7",
        "Breakpoint" => "keys:Ctrl+Shift+B", "RunToLine" => "keys:Ctrl+R",
        "Problems" => "quick:Problems", "Console" => "quick:Console", "ProjectExplorer" => "quick:Project Explorer",
        _ => throw new ArgumentException(cmd),
    };

    static async Task RunEclipse(string cmd)
    {
        var c = EclipseCommand(cmd);
        if (c.StartsWith("keys:"))
        {
            InputSim.SendCombo(c[5..]);
            return;
        }
        InputSim.SendCombo("Ctrl+3");
        await Task.Delay(350);
        InputSim.TypeText(c[6..]);
        await Task.Delay(500);   // l'elenco di Accesso rapido si filtra con un po' di ritardo
        InputSim.SendCombo("Enter");
    }

    /// <summary>Scorciatoie predefinite di Notepad++ (solo lettere e tasti funzione: indipendenti dal layout).</summary>
    static string NotepadPPKeys(string cmd) => cmd switch
    {
        "New" => "Ctrl+N", "Open" => "Ctrl+O", "Save" => "Ctrl+S", "SaveAll" => "Ctrl+Shift+S", "Close" => "Ctrl+W",
        "CloseAll" => "Ctrl+Shift+W", "Reopen" => "Ctrl+Shift+T", "NextTab" => "Ctrl+PageDown", "PrevTab" => "Ctrl+PageUp",
        "Find" => "Ctrl+F", "Replace" => "Ctrl+H", "FindInFiles" => "Ctrl+Shift+F", "FindNext" => "F3", "FindPrev" => "Shift+F3",
        "GoToLine" => "Ctrl+G", "Bookmark" => "Ctrl+F2", "NextBookmark" => "F2", "PrevBookmark" => "Shift+F2",
        "Duplicate" => "Ctrl+D", "DeleteLine" => "Ctrl+Shift+L", "LineUp" => "Ctrl+Shift+Up", "LineDown" => "Ctrl+Shift+Down",
        "JoinLines" => "Ctrl+J", "Upper" => "Ctrl+Shift+U", "Lower" => "Ctrl+U", "Comment" => "Ctrl+Q",
        "BlockComment" => "Ctrl+K", "BlockUncomment" => "Ctrl+Shift+K", "ColumnEditor" => "Alt+C",
        "FoldAll" => "Alt+0", "UnfoldAll" => "Alt+Shift+0", "ZoomIn" => "Ctrl+add", "ZoomOut" => "Ctrl+subtract",
        "ZoomReset" => "Ctrl+divide", "MacroRecord" => "Ctrl+Shift+R", "MacroPlay" => "Ctrl+Shift+P", "Run" => "F5",
        "FullScreen" => "F11", "Distraction" => "F12",
        _ => throw new ArgumentException(cmd),
    };

    /// <summary>Comandi di Visual Studio (profilo Generale): "keys:..." per le scorciatoie con sole lettere e tasti
    /// funzione, "cmd:..." per quelle che dipendono dal layout della tastiera o non hanno scorciatoia
    /// (si esegue il comando dalla Finestra di comando).</summary>
    static string VisualStudioCommand(string cmd) => cmd switch
    {
        "Build" => "keys:Ctrl+Shift+B", "Rebuild" => "cmd:Build.RebuildSolution", "Clean" => "cmd:Build.CleanSolution",
        "CancelBuild" => "cmd:Build.Cancel", "Debug" => "keys:F5", "Run" => "keys:Ctrl+F5", "StopDebug" => "keys:Shift+F5",
        "RestartDebug" => "keys:Ctrl+Shift+F5", "StepOver" => "keys:F10", "StepInto" => "keys:F11", "StepOut" => "keys:Shift+F11",
        "Breakpoint" => "keys:F9", "RunToCursor" => "keys:Ctrl+F10", "HotReload" => "keys:Alt+F10",
        "Attach" => "cmd:Debug.AttachtoProcess",
        "Comment" => "keys:Ctrl+K Ctrl+C", "Uncomment" => "keys:Ctrl+K Ctrl+U", "Format" => "keys:Ctrl+K Ctrl+D",
        "FormatSelection" => "keys:Ctrl+K Ctrl+F", "Rename" => "keys:Ctrl+R Ctrl+R", "Definition" => "keys:F12",
        "Peek" => "keys:Alt+F12", "References" => "keys:Shift+F12", "GoToAll" => "keys:Ctrl+T",
        "QuickActions" => "cmd:View.QuickActions", "Back" => "cmd:View.NavigateBackward", "Forward" => "cmd:View.NavigateForward",
        "Save" => "keys:Ctrl+S", "SaveAll" => "keys:Ctrl+Shift+S", "CloseDoc" => "keys:Ctrl+F4",
        "SolutionExplorer" => "cmd:View.SolutionExplorer", "ErrorList" => "cmd:View.ErrorList", "Output" => "cmd:View.Output",
        "Terminal" => "cmd:View.Terminal", "Git" => "cmd:View.GitWindow", "FindInFiles" => "keys:Ctrl+Shift+F",
        "Search" => "keys:Ctrl+Q", "TestExplorer" => "cmd:TestExplorer.ShowTestExplorer", "RunAllTests" => "cmd:TestExplorer.RunAllTests",
        _ => throw new ArgumentException(cmd),
    };

    static async Task RunVisualStudio(string cmd)
    {
        var c = VisualStudioCommand(cmd);
        if (c.StartsWith("keys:"))
        {
            InputSim.SendCombo(c[5..]);
            return;
        }
        InputSim.SendCombo("Ctrl+Alt+A");   // Finestra di comando
        await Task.Delay(300);
        InputSim.TypeText(c[4..]);
        await Task.Delay(150);
        InputSim.SendCombo("Enter");
    }

    /// <summary>Comandi di VS Code: "keys:..." per le scorciatoie che non dipendono dalla tastiera,
    /// "palette:..." per quelle che cambiano con il layout (si usa la riga di comando: i nomi inglesi valgono
    /// anche con VS Code in italiano).</summary>
    static string VsCodeCommand(string cmd) => cmd switch
    {
        "Palette" => "keys:Ctrl+Shift+P", "QuickOpen" => "keys:Ctrl+P", "Save" => "keys:Ctrl+S",
        "SaveAll" => "palette:File: Save All", "CloseEditor" => "keys:Ctrl+F4", "ReopenEditor" => "keys:Ctrl+Shift+T",
        "NextEditor" => "keys:Ctrl+PageDown", "PrevEditor" => "keys:Ctrl+PageUp", "SplitEditor" => "palette:View: Split Editor",
        "Sidebar" => "keys:Ctrl+B", "Explorer" => "keys:Ctrl+Shift+E", "Search" => "keys:Ctrl+Shift+F",
        "Git" => "keys:Ctrl+Shift+G", "DebugView" => "keys:Ctrl+Shift+D", "Extensions" => "keys:Ctrl+Shift+X",
        "Problems" => "keys:Ctrl+Shift+M", "Terminal" => "palette:View: Toggle Terminal",
        "NewTerminal" => "palette:Terminal: Create New Terminal", "ZenMode" => "palette:View: Toggle Zen Mode",
        "GoToSymbol" => "keys:Ctrl+Shift+O", "GoToLine" => "keys:Ctrl+G", "Definition" => "keys:F12", "Peek" => "keys:Alt+F12",
        "References" => "keys:Shift+F12", "Rename" => "keys:F2", "Format" => "keys:Shift+Alt+F",
        "Comment" => "palette:Toggle Line Comment", "QuickFix" => "palette:Quick Fix",
        "Back" => "palette:Go Back", "Forward" => "palette:Go Forward", "Build" => "keys:Ctrl+Shift+B",
        "Debug" => "keys:F5", "Run" => "keys:Ctrl+F5", "StopDebug" => "keys:Shift+F5", "RestartDebug" => "keys:Ctrl+Shift+F5",
        "StepOver" => "keys:F10", "StepInto" => "keys:F11", "StepOut" => "keys:Shift+F11", "Breakpoint" => "keys:F9",
        _ => throw new ArgumentException(cmd),
    };

    static async Task RunVsCode(string cmd)
    {
        var c = VsCodeCommand(cmd);
        if (c.StartsWith("keys:"))
        {
            InputSim.SendCombo(c[5..]);
            return;
        }
        InputSim.SendCombo("Ctrl+Shift+P");
        await Task.Delay(250);
        InputSim.TypeText(c[8..]);
        await Task.Delay(250);
        InputSim.SendCombo("Enter");
    }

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
        catch (Exception ex) { Log.Write(Loc.T($"Azione {a.Summary}: {ex.Message}", $"Action {a.Summary}: {ex.Message}")); }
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
            case ActionType.VsCode: await RunVsCode(a.Keys); break;
            case ActionType.VisualStudio: await RunVisualStudio(a.Keys); break;
            case ActionType.NotepadPP: InputSim.SendCombo(NotepadPPKeys(a.Keys)); break;
            case ActionType.Word: OfficeCommands.Run(OfficeCommands.App.Word, a.Keys); break;
            case ActionType.Excel: OfficeCommands.Run(OfficeCommands.App.Excel, a.Keys); break;
            case ActionType.Eclipse: await RunEclipse(a.Keys); break;
            case ActionType.Outlook: InputSim.SendCombo(OutlookKeys(a.Keys)); break;
            case ActionType.Explorer: await RunExplorer(a.Keys); break;
            case ActionType.Terminal:
                var tc = TerminalCommand(a.Keys);
                if (tc.StartsWith("keys:")) InputSim.SendCombo(tc[5..]);
                else InputSim.TypeText(tc[5..]);
                break;
            case ActionType.Vlc: InputSim.SendCombo(VlcKeys(a.Keys)); break;
            case ActionType.Teams: await RunTeams(a.Keys); break;
            case ActionType.Meet: await RunMeet(a.Keys); break;
            case ActionType.PowerPoint: OfficeCommands.Run(OfficeCommands.App.PowerPoint, a.Keys); break;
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
        Loc.T("Una riga per passo:", "One line per step:") + "\n  keys Ctrl+C\n  text " + Loc.T("Testo da digitare", "Text to type") + "\n  wait 500\n  run notepad.exe\n  media PlayPause | volume Up | system Lock | window Close | browser NewTab | vscode Terminal | vs Build | npp Duplicate | word Bold | excel AutoSum | eclipse Build | outlook Reply | explorer NewFolder | terminal Clear | vlc PlayPause | teams Mute | meet Mute | powerpoint ShowNext";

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
                case "vscode": await Run(new ActionDef { Type = ActionType.VsCode, Keys = arg }); break;
                case "vs": await Run(new ActionDef { Type = ActionType.VisualStudio, Keys = arg }); break;
                case "npp": await Run(new ActionDef { Type = ActionType.NotepadPP, Keys = arg }); break;
                case "word": await Run(new ActionDef { Type = ActionType.Word, Keys = arg }); break;
                case "excel": await Run(new ActionDef { Type = ActionType.Excel, Keys = arg }); break;
                case "eclipse": await Run(new ActionDef { Type = ActionType.Eclipse, Keys = arg }); break;
                case "outlook": await Run(new ActionDef { Type = ActionType.Outlook, Keys = arg }); break;
                case "explorer": await Run(new ActionDef { Type = ActionType.Explorer, Keys = arg }); break;
                case "terminal": await Run(new ActionDef { Type = ActionType.Terminal, Keys = arg }); break;
                case "vlc": await Run(new ActionDef { Type = ActionType.Vlc, Keys = arg }); break;
                case "teams": await Run(new ActionDef { Type = ActionType.Teams, Keys = arg }); break;
                case "meet": await Run(new ActionDef { Type = ActionType.Meet, Keys = arg }); break;
                case "powerpoint": await Run(new ActionDef { Type = ActionType.PowerPoint, Keys = arg }); break;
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
        if (a.FocusIfRunning && WindowTools.FocusApp(path)) return;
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
