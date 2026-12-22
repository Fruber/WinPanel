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
        (ActionType.VsCode, "Palette", "Riga di comando"), (ActionType.VsCode, "QuickOpen", "Apri file veloce"),
        (ActionType.VsCode, "Save", "Salva"), (ActionType.VsCode, "SaveAll", "Salva tutto"),
        (ActionType.VsCode, "CloseEditor", "Chiudi editor"), (ActionType.VsCode, "ReopenEditor", "Riapri editor chiuso"),
        (ActionType.VsCode, "NextEditor", "Editor successivo"), (ActionType.VsCode, "PrevEditor", "Editor precedente"),
        (ActionType.VsCode, "SplitEditor", "Dividi editor"), (ActionType.VsCode, "Sidebar", "Mostra/nascondi barra laterale"),
        (ActionType.VsCode, "Explorer", "Esplora risorse"), (ActionType.VsCode, "Search", "Cerca nei file"),
        (ActionType.VsCode, "Git", "Controllo del codice sorgente"), (ActionType.VsCode, "DebugView", "Vista Esegui e debug"),
        (ActionType.VsCode, "Extensions", "Estensioni"), (ActionType.VsCode, "Problems", "Problemi"),
        (ActionType.VsCode, "Terminal", "Mostra/nascondi terminale"), (ActionType.VsCode, "NewTerminal", "Nuovo terminale"),
        (ActionType.VsCode, "ZenMode", "Modalità Zen"), (ActionType.VsCode, "GoToSymbol", "Vai al simbolo"),
        (ActionType.VsCode, "GoToLine", "Vai alla riga"), (ActionType.VsCode, "Definition", "Vai alla definizione"),
        (ActionType.VsCode, "Peek", "Visualizza definizione"), (ActionType.VsCode, "References", "Trova riferimenti"),
        (ActionType.VsCode, "Rename", "Rinomina simbolo"), (ActionType.VsCode, "Format", "Formatta documento"),
        (ActionType.VsCode, "Comment", "Commenta riga"), (ActionType.VsCode, "QuickFix", "Correzione rapida"),
        (ActionType.VsCode, "Back", "Torna indietro"), (ActionType.VsCode, "Forward", "Vai avanti"),
        (ActionType.VsCode, "Build", "Esegui attività di compilazione"), (ActionType.VsCode, "Debug", "Avvia debug"),
        (ActionType.VsCode, "Run", "Esegui senza debug"), (ActionType.VsCode, "StopDebug", "Arresta debug"),
        (ActionType.VsCode, "RestartDebug", "Riavvia debug"), (ActionType.VsCode, "StepOver", "Esegui istruzione/routine"),
        (ActionType.VsCode, "StepInto", "Esegui istruzione"), (ActionType.VsCode, "StepOut", "Esci da istruzione/routine"),
        (ActionType.VsCode, "Breakpoint", "Attiva/disattiva punto di interruzione"),
        (ActionType.VisualStudio, "Build", "Compila soluzione"), (ActionType.VisualStudio, "Rebuild", "Ricompila soluzione"),
        (ActionType.VisualStudio, "Clean", "Pulisci soluzione"), (ActionType.VisualStudio, "CancelBuild", "Annulla compilazione"),
        (ActionType.VisualStudio, "Debug", "Avvia debug"), (ActionType.VisualStudio, "Run", "Avvia senza debug"),
        (ActionType.VisualStudio, "StopDebug", "Arresta debug"), (ActionType.VisualStudio, "RestartDebug", "Riavvia debug"),
        (ActionType.VisualStudio, "StepOver", "Esegui istruzione/routine"), (ActionType.VisualStudio, "StepInto", "Esegui istruzione"),
        (ActionType.VisualStudio, "StepOut", "Esci da istruzione/routine"), (ActionType.VisualStudio, "Breakpoint", "Attiva/disattiva punto di interruzione"),
        (ActionType.VisualStudio, "RunToCursor", "Esegui fino al cursore"), (ActionType.VisualStudio, "HotReload", "Ricaricamento rapido"),
        (ActionType.VisualStudio, "Attach", "Connetti a processo"),
        (ActionType.VisualStudio, "Comment", "Commenta selezione"), (ActionType.VisualStudio, "Uncomment", "Rimuovi commento"),
        (ActionType.VisualStudio, "Format", "Formatta documento"), (ActionType.VisualStudio, "FormatSelection", "Formatta selezione"),
        (ActionType.VisualStudio, "Rename", "Rinomina"), (ActionType.VisualStudio, "Definition", "Vai alla definizione"),
        (ActionType.VisualStudio, "Peek", "Visualizza definizione"), (ActionType.VisualStudio, "References", "Trova tutti i riferimenti"),
        (ActionType.VisualStudio, "GoToAll", "Vai a tutto"), (ActionType.VisualStudio, "QuickActions", "Azioni rapide"),
        (ActionType.VisualStudio, "Back", "Torna indietro"), (ActionType.VisualStudio, "Forward", "Vai avanti"),
        (ActionType.VisualStudio, "Save", "Salva"), (ActionType.VisualStudio, "SaveAll", "Salva tutto"),
        (ActionType.VisualStudio, "CloseDoc", "Chiudi documento"), (ActionType.VisualStudio, "SolutionExplorer", "Esplora soluzioni"),
        (ActionType.VisualStudio, "ErrorList", "Elenco errori"), (ActionType.VisualStudio, "Output", "Output"),
        (ActionType.VisualStudio, "Terminal", "Terminale"), (ActionType.VisualStudio, "Git", "Modifiche Git"),
        (ActionType.VisualStudio, "FindInFiles", "Cerca nei file"), (ActionType.VisualStudio, "Search", "Ricerca funzionalità"),
        (ActionType.VisualStudio, "TestExplorer", "Esplora test"), (ActionType.VisualStudio, "RunAllTests", "Esegui tutti i test"),
        (ActionType.NotepadPP, "New", "Nuovo"), (ActionType.NotepadPP, "Open", "Apri"), (ActionType.NotepadPP, "Save", "Salva"),
        (ActionType.NotepadPP, "SaveAll", "Salva tutto"), (ActionType.NotepadPP, "Close", "Chiudi"),
        (ActionType.NotepadPP, "CloseAll", "Chiudi tutto"), (ActionType.NotepadPP, "Reopen", "Riapri file chiuso"),
        (ActionType.NotepadPP, "NextTab", "Scheda successiva"), (ActionType.NotepadPP, "PrevTab", "Scheda precedente"),
        (ActionType.NotepadPP, "Find", "Trova"), (ActionType.NotepadPP, "Replace", "Sostituisci"),
        (ActionType.NotepadPP, "FindInFiles", "Cerca nei file"), (ActionType.NotepadPP, "FindNext", "Trova successivo"),
        (ActionType.NotepadPP, "FindPrev", "Trova precedente"), (ActionType.NotepadPP, "GoToLine", "Vai alla riga"),
        (ActionType.NotepadPP, "Bookmark", "Attiva/disattiva segnalibro"), (ActionType.NotepadPP, "NextBookmark", "Segnalibro successivo"),
        (ActionType.NotepadPP, "PrevBookmark", "Segnalibro precedente"), (ActionType.NotepadPP, "Duplicate", "Duplica riga"),
        (ActionType.NotepadPP, "DeleteLine", "Elimina riga"), (ActionType.NotepadPP, "LineUp", "Sposta riga su"),
        (ActionType.NotepadPP, "LineDown", "Sposta riga giù"), (ActionType.NotepadPP, "JoinLines", "Unisci righe"),
        (ActionType.NotepadPP, "Upper", "MAIUSCOLO"), (ActionType.NotepadPP, "Lower", "minuscolo"),
        (ActionType.NotepadPP, "Comment", "Commenta/decommenta riga"), (ActionType.NotepadPP, "BlockComment", "Commento a blocco"),
        (ActionType.NotepadPP, "BlockUncomment", "Rimuovi commento a blocco"), (ActionType.NotepadPP, "ColumnEditor", "Editor di colonna"),
        (ActionType.NotepadPP, "FoldAll", "Comprimi tutto"), (ActionType.NotepadPP, "UnfoldAll", "Espandi tutto"),
        (ActionType.NotepadPP, "ZoomIn", "Zoom +"), (ActionType.NotepadPP, "ZoomOut", "Zoom -"),
        (ActionType.NotepadPP, "ZoomReset", "Zoom 100%"), (ActionType.NotepadPP, "MacroRecord", "Registra/ferma macro"),
        (ActionType.NotepadPP, "MacroPlay", "Esegui macro"), (ActionType.NotepadPP, "Run", "Esegui..."),
        (ActionType.NotepadPP, "FullScreen", "Schermo intero"), (ActionType.NotepadPP, "Distraction", "Senza distrazioni (post-it)"),
        (ActionType.Word, "Bold", "Grassetto"), (ActionType.Word, "Italic", "Corsivo"), (ActionType.Word, "Underline", "Sottolineato"),
        (ActionType.Word, "Strikethrough", "Barrato"), (ActionType.Word, "Subscript", "Pedice"), (ActionType.Word, "Superscript", "Apice"),
        (ActionType.Word, "FontBigger", "Ingrandisci carattere"), (ActionType.Word, "FontSmaller", "Riduci carattere"),
        (ActionType.Word, "Highlight", "Evidenzia"), (ActionType.Word, "ChangeCase", "Maiuscole/minuscole"),
        (ActionType.Word, "ClearFormatting", "Cancella formattazione"), (ActionType.Word, "FormatPainter", "Copia formato"),
        (ActionType.Word, "AlignLeft", "Allinea a sinistra"), (ActionType.Word, "AlignCenter", "Centra"),
        (ActionType.Word, "AlignRight", "Allinea a destra"), (ActionType.Word, "AlignJustify", "Giustifica"),
        (ActionType.Word, "Bullets", "Elenco puntato"), (ActionType.Word, "Numbering", "Elenco numerato"),
        (ActionType.Word, "IndentMore", "Aumenta rientro"), (ActionType.Word, "IndentLess", "Riduci rientro"),
        (ActionType.Word, "Heading1", "Titolo 1"), (ActionType.Word, "Heading2", "Titolo 2"), (ActionType.Word, "Heading3", "Titolo 3"),
        (ActionType.Word, "Normal", "Stile Normale"), (ActionType.Word, "ParagraphMarks", "Mostra tutto (¶)"),
        (ActionType.Word, "PageBreakInsertWord", "Interruzione di pagina"), (ActionType.Word, "PictureInsertFromFile", "Inserisci immagine"),
        (ActionType.Word, "HyperlinkInsert", "Collegamento"), (ActionType.Word, "FindDialog", "Trova"),
        (ActionType.Word, "ReplaceDialog", "Sostituisci"), (ActionType.Word, "SpellingAndGrammar", "Ortografia e grammatica"),
        (ActionType.Word, "WordCount", "Conteggio parole"), (ActionType.Word, "ReviewTrackChanges", "Revisioni (attiva/disattiva)"),
        (ActionType.Word, "ReviewNewComment", "Nuovo commento"), (ActionType.Word, "PasteTextOnly", "Incolla solo testo"),
        (ActionType.Word, "FileSave", "Salva"), (ActionType.Word, "FileSaveAs", "Salva con nome"),
        (ActionType.Word, "FilePrintPreview", "Anteprima di stampa"), (ActionType.Word, "FilePrintQuick", "Stampa immediata"),
        (ActionType.Word, "Undo", "Annulla"), (ActionType.Word, "Redo", "Ripeti"),
        (ActionType.Excel, "AutoSum", "Somma automatica"), (ActionType.Excel, "SortAsc", "Ordina crescente"),
        (ActionType.Excel, "SortDesc", "Ordina decrescente"), (ActionType.Excel, "Filter", "Filtro"),
        (ActionType.Excel, "MergeCenter", "Unisci e centra"), (ActionType.Excel, "WrapText", "Testo a capo"),
        (ActionType.Excel, "AccountingFormat", "Formato contabilità"), (ActionType.Excel, "PercentStyle", "Percentuale"),
        (ActionType.Excel, "CommaStyle", "Separatore delle migliaia"), (ActionType.Excel, "DecimalsIncrease", "Aumenta decimali"),
        (ActionType.Excel, "DecimalsDecrease", "Diminuisci decimali"), (ActionType.Excel, "FreezePanes", "Blocca/sblocca riquadri"),
        (ActionType.Excel, "TableInsertExcel", "Formatta come tabella"), (ActionType.Excel, "PivotTableInsert", "Tabella pivot"),
        (ActionType.Excel, "BordersAll", "Tutti i bordi"), (ActionType.Excel, "FormatPainter", "Copia formato"),
        (ActionType.Excel, "ClearFormats", "Cancella formati"), (ActionType.Excel, "Bold", "Grassetto"),
        (ActionType.Excel, "Italic", "Corsivo"), (ActionType.Excel, "Underline", "Sottolineato"),
        (ActionType.Excel, "AlignLeft", "Allinea a sinistra"), (ActionType.Excel, "AlignCenter", "Centra"),
        (ActionType.Excel, "AlignRight", "Allinea a destra"), (ActionType.Excel, "SheetRowsInsert", "Inserisci riga"),
        (ActionType.Excel, "SheetColumnsInsert", "Inserisci colonna"), (ActionType.Excel, "SheetRowsDelete", "Elimina riga"),
        (ActionType.Excel, "SheetColumnsDelete", "Elimina colonna"), (ActionType.Excel, "FillDown", "Riempi in basso"),
        (ActionType.Excel, "FillRight", "Riempi a destra"), (ActionType.Excel, "AutoFit", "Adatta larghezza colonne"),
        (ActionType.Excel, "PasteValues", "Incolla valori"), (ActionType.Excel, "FunctionWizard", "Inserisci funzione"),
        (ActionType.Excel, "CalculateNow", "Ricalcola"), (ActionType.Excel, "NewSheet", "Nuovo foglio"),
        (ActionType.Excel, "FileSave", "Salva"), (ActionType.Excel, "Undo", "Annulla"), (ActionType.Excel, "Redo", "Ripeti"),
        (ActionType.Eclipse, "Save", "Salva"), (ActionType.Eclipse, "SaveAll", "Salva tutto"), (ActionType.Eclipse, "Close", "Chiudi editor"),
        (ActionType.Eclipse, "CloseAll", "Chiudi tutti gli editor"), (ActionType.Eclipse, "OpenResource", "Apri risorsa"),
        (ActionType.Eclipse, "OpenType", "Apri tipo"), (ActionType.Eclipse, "QuickAccess", "Accesso rapido"),
        (ActionType.Eclipse, "QuickOutline", "Struttura rapida"), (ActionType.Eclipse, "Search", "Cerca"),
        (ActionType.Eclipse, "Find", "Trova/sostituisci"), (ActionType.Eclipse, "GoToLine", "Vai alla riga"),
        (ActionType.Eclipse, "Format", "Formatta"), (ActionType.Eclipse, "OrganizeImports", "Organizza import"),
        (ActionType.Eclipse, "Comment", "Commenta/decommenta"), (ActionType.Eclipse, "ContentAssist", "Completamento"),
        (ActionType.Eclipse, "QuickFix", "Correzione rapida"), (ActionType.Eclipse, "Rename", "Rinomina"),
        (ActionType.Eclipse, "Declaration", "Apri dichiarazione"), (ActionType.Eclipse, "CallHierarchy", "Gerarchia delle chiamate"),
        (ActionType.Eclipse, "TypeHierarchy", "Gerarchia dei tipi"), (ActionType.Eclipse, "References", "Riferimenti nell'area di lavoro"),
        (ActionType.Eclipse, "Back", "Indietro"), (ActionType.Eclipse, "Forward", "Avanti"), (ActionType.Eclipse, "LastEdit", "Ultima modifica"),
        (ActionType.Eclipse, "NextEditor", "Editor successivo"), (ActionType.Eclipse, "Maximize", "Ingrandisci/riduci editor"),
        (ActionType.Eclipse, "DuplicateLine", "Duplica riga"), (ActionType.Eclipse, "DeleteLine", "Elimina riga"),
        (ActionType.Eclipse, "LineUp", "Sposta riga su"), (ActionType.Eclipse, "LineDown", "Sposta riga giù"),
        (ActionType.Eclipse, "Build", "Compila tutto"), (ActionType.Eclipse, "Run", "Esegui"), (ActionType.Eclipse, "Debug", "Debug"),
        (ActionType.Eclipse, "Terminate", "Termina"), (ActionType.Eclipse, "Resume", "Riprendi"), (ActionType.Eclipse, "StepOver", "Passo"),
        (ActionType.Eclipse, "StepInto", "Entra"), (ActionType.Eclipse, "StepReturn", "Esci"),
        (ActionType.Eclipse, "Breakpoint", "Attiva/disattiva breakpoint"), (ActionType.Eclipse, "RunToLine", "Esegui fino alla riga"),
        (ActionType.Eclipse, "Problems", "Vista Problemi"), (ActionType.Eclipse, "Console", "Vista Console"),
        (ActionType.Eclipse, "ProjectExplorer", "Esplora progetti"),
        (ActionType.Outlook, "NewMail", "Nuovo messaggio"), (ActionType.Outlook, "Reply", "Rispondi"),
        (ActionType.Outlook, "ReplyAll", "Rispondi a tutti"), (ActionType.Outlook, "Forward", "Inoltra"),
        (ActionType.Outlook, "Send", "Invia (nel messaggio)"), (ActionType.Outlook, "Delete", "Elimina"),
        (ActionType.Outlook, "Archive", "Archivia"), (ActionType.Outlook, "Move", "Sposta in cartella"),
        (ActionType.Outlook, "MarkRead", "Segna come letto"), (ActionType.Outlook, "MarkUnread", "Segna come da leggere"),
        (ActionType.Outlook, "Flag", "Contrassegna"), (ActionType.Outlook, "Ignore", "Ignora conversazione"),
        (ActionType.Outlook, "Search", "Cerca"), (ActionType.Outlook, "NextItem", "Elemento successivo"),
        (ActionType.Outlook, "PrevItem", "Elemento precedente"), (ActionType.Outlook, "SendReceive", "Invia/ricevi"),
        (ActionType.Outlook, "Mail", "Posta"), (ActionType.Outlook, "Calendar", "Calendario"),
        (ActionType.Outlook, "Contacts", "Contatti"), (ActionType.Outlook, "Tasks", "Attività"),
        (ActionType.Outlook, "NewAppointment", "Nuovo appuntamento"), (ActionType.Outlook, "NewMeeting", "Nuova riunione"),
        (ActionType.Outlook, "NewContact", "Nuovo contatto"), (ActionType.Outlook, "NewTask", "Nuova attività"),
        (ActionType.Outlook, "AddressBook", "Rubrica"), (ActionType.Outlook, "Print", "Stampa"),
        (ActionType.Outlook, "Close", "Chiudi messaggio"),
        (ActionType.Explorer, "Back", "Indietro"), (ActionType.Explorer, "Forward", "Avanti"), (ActionType.Explorer, "Up", "Cartella superiore"),
        (ActionType.Explorer, "Refresh", "Aggiorna"), (ActionType.Explorer, "Address", "Barra degli indirizzi"),
        (ActionType.Explorer, "Search", "Cerca"), (ActionType.Explorer, "NewFolder", "Nuova cartella"),
        (ActionType.Explorer, "Rename", "Rinomina"), (ActionType.Explorer, "Delete", "Elimina (nel Cestino)"),
        (ActionType.Explorer, "Properties", "Proprietà"), (ActionType.Explorer, "CopyPath", "Copia percorso"),
        (ActionType.Explorer, "SelectAll", "Seleziona tutto"), (ActionType.Explorer, "NewWindow", "Nuova finestra"),
        (ActionType.Explorer, "NewTab", "Nuova scheda"), (ActionType.Explorer, "CloseTab", "Chiudi scheda"),
        (ActionType.Explorer, "PreviewPane", "Riquadro di anteprima"), (ActionType.Explorer, "DetailsPane", "Riquadro dei dettagli"),
        (ActionType.Explorer, "ViewDetails", "Visualizza: dettagli"), (ActionType.Explorer, "ViewList", "Visualizza: elenco"),
        (ActionType.Explorer, "ViewIcons", "Visualizza: icone grandi"), (ActionType.Explorer, "ToggleHidden", "Mostra/nascondi file nascosti"),
        (ActionType.Explorer, "TerminalHere", "Apri il terminale qui"), (ActionType.Explorer, "VsCodeHere", "Apri VS Code qui"),
        (ActionType.Terminal, "NewTab", "Nuova scheda"), (ActionType.Terminal, "CloseTab", "Chiudi scheda/riquadro"),
        (ActionType.Terminal, "NextTab", "Scheda successiva"), (ActionType.Terminal, "PrevTab", "Scheda precedente"),
        (ActionType.Terminal, "Split", "Dividi riquadro"), (ActionType.Terminal, "SplitH", "Dividi in orizzontale"),
        (ActionType.Terminal, "SplitV", "Dividi in verticale"), (ActionType.Terminal, "FocusLeft", "Riquadro a sinistra"),
        (ActionType.Terminal, "FocusRight", "Riquadro a destra"), (ActionType.Terminal, "FocusUp", "Riquadro sopra"),
        (ActionType.Terminal, "FocusDown", "Riquadro sotto"), (ActionType.Terminal, "Copy", "Copia"),
        (ActionType.Terminal, "Paste", "Incolla"), (ActionType.Terminal, "Find", "Cerca"),
        (ActionType.Terminal, "Palette", "Riga di comando del Terminale"), (ActionType.Terminal, "Settings", "Impostazioni"),
        (ActionType.Terminal, "ZoomIn", "Carattere più grande"), (ActionType.Terminal, "ZoomOut", "Carattere più piccolo"),
        (ActionType.Terminal, "ZoomReset", "Carattere normale"), (ActionType.Terminal, "Interrupt", "Interrompi (Ctrl+C)"),
        (ActionType.Terminal, "Clear", "Pulisci lo schermo (cls)"), (ActionType.Terminal, "PrevCommand", "Comando precedente"),
        (ActionType.Terminal, "RunLast", "Riesegui l'ultimo comando"), (ActionType.Terminal, "ScrollUp", "Scorri su"),
        (ActionType.Terminal, "ScrollDown", "Scorri giù"), (ActionType.Terminal, "FullScreen", "Schermo intero"),
        (ActionType.Terminal, "Exit", "Esci (exit)"),
        (ActionType.Vlc, "PlayPause", "Play / Pausa"), (ActionType.Vlc, "Stop", "Stop"), (ActionType.Vlc, "Next", "Successivo"),
        (ActionType.Vlc, "Prev", "Precedente"), (ActionType.Vlc, "FullScreen", "Schermo intero"), (ActionType.Vlc, "Mute", "Muto"),
        (ActionType.Vlc, "VolumeUp", "Volume +"), (ActionType.Vlc, "VolumeDown", "Volume -"),
        (ActionType.Vlc, "Back3", "Indietro 3 s"), (ActionType.Vlc, "Forward3", "Avanti 3 s"),
        (ActionType.Vlc, "Back10", "Indietro 10 s"), (ActionType.Vlc, "Forward10", "Avanti 10 s"),
        (ActionType.Vlc, "Back60", "Indietro 1 min"), (ActionType.Vlc, "Forward60", "Avanti 1 min"),
        (ActionType.Vlc, "Faster", "Più veloce"), (ActionType.Vlc, "Slower", "Più lento"), (ActionType.Vlc, "Frame", "Fotogramma successivo"),
        (ActionType.Vlc, "Subtitles", "Sottotitoli (cambia)"), (ActionType.Vlc, "AudioTrack", "Traccia audio (cambia)"),
        (ActionType.Vlc, "Aspect", "Proporzioni (cambia)"), (ActionType.Vlc, "Snapshot", "Istantanea"),
        (ActionType.Vlc, "Loop", "Ripeti"), (ActionType.Vlc, "Random", "Casuale"), (ActionType.Vlc, "Open", "Apri file"),
        (ActionType.Vlc, "Playlist", "Playlist"),
        (ActionType.Teams, "Mute", "Microfono (attiva/disattiva)"), (ActionType.Teams, "Camera", "Videocamera (attiva/disattiva)"),
        (ActionType.Teams, "Hand", "Alza/abbassa la mano"), (ActionType.Teams, "Share", "Condividi schermo"),
        (ActionType.Teams, "Leave", "Esci dalla riunione"), (ActionType.Teams, "AcceptVideo", "Accetta con video"),
        (ActionType.Teams, "AcceptAudio", "Accetta con audio"), (ActionType.Teams, "Decline", "Rifiuta chiamata"),
        (ActionType.Teams, "Activity", "Attività"), (ActionType.Teams, "Chat", "Chat"), (ActionType.Teams, "TeamsView", "Teams"),
        (ActionType.Teams, "Calendar", "Calendario"), (ActionType.Teams, "Calls", "Chiamate"), (ActionType.Teams, "Files", "File"),
        (ActionType.Teams, "Shortcuts", "Elenco scorciatoie"),
        (ActionType.Meet, "Mute", "Microfono (attiva/disattiva)"), (ActionType.Meet, "Camera", "Videocamera (attiva/disattiva)"),
        (ActionType.Meet, "Hand", "Alza/abbassa la mano"), (ActionType.Meet, "Chat", "Chat"),
        (ActionType.Meet, "Captions", "Sottotitoli"), (ActionType.Meet, "Leave", "Esci (chiude la scheda)"),
        (ActionType.PowerPoint, "SlideShowFromBeginning", "Presentazione dall'inizio"),
        (ActionType.PowerPoint, "SlideShowFromCurrent", "Presentazione dalla diapositiva corrente"),
        (ActionType.PowerPoint, "ShowNext", "Presentazione: avanti"), (ActionType.PowerPoint, "ShowPrev", "Presentazione: indietro"),
        (ActionType.PowerPoint, "ShowFirst", "Presentazione: prima diapositiva"), (ActionType.PowerPoint, "ShowLast", "Presentazione: ultima diapositiva"),
        (ActionType.PowerPoint, "ShowBlack", "Presentazione: schermo nero"), (ActionType.PowerPoint, "ShowWhite", "Presentazione: schermo bianco"),
        (ActionType.PowerPoint, "ShowPen", "Presentazione: penna/freccia"), (ActionType.PowerPoint, "ShowEnd", "Termina la presentazione"),
        (ActionType.PowerPoint, "SlideNew", "Nuova diapositiva"), (ActionType.PowerPoint, "DuplicateSelectedSlides", "Duplica diapositiva"),
        (ActionType.PowerPoint, "SlideHide", "Nascondi diapositiva"), (ActionType.PowerPoint, "SlideReset", "Reimposta diapositiva"),
        (ActionType.PowerPoint, "TextBoxInsert", "Casella di testo"), (ActionType.PowerPoint, "PictureInsertFromFile", "Inserisci immagine"),
        (ActionType.PowerPoint, "Bold", "Grassetto"), (ActionType.PowerPoint, "Italic", "Corsivo"), (ActionType.PowerPoint, "Underline", "Sottolineato"),
        (ActionType.PowerPoint, "FontSizeIncrease", "Carattere più grande"), (ActionType.PowerPoint, "FontSizeDecrease", "Carattere più piccolo"),
        (ActionType.PowerPoint, "AlignLeft", "Allinea a sinistra"), (ActionType.PowerPoint, "AlignCenter", "Centra"),
        (ActionType.PowerPoint, "AlignRight", "Allinea a destra"), (ActionType.PowerPoint, "ClearFormatting", "Cancella formattazione"),
        (ActionType.PowerPoint, "FormatPainter", "Copia formato"), (ActionType.PowerPoint, "ViewSlideSorterView", "Sequenza diapositive"),
        (ActionType.PowerPoint, "ViewNotesPageView", "Pagina note"), (ActionType.PowerPoint, "ReviewNewComment", "Nuovo commento"),
        (ActionType.PowerPoint, "FileSave", "Salva"), (ActionType.PowerPoint, "Undo", "Annulla"), (ActionType.PowerPoint, "Redo", "Ripeti"),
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
                Log.Write("Teams non è aperto");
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
                Log.Write("Nessuna finestra di Google Meet (la scheda della riunione deve essere quella visibile)");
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
        Log.Write(shown ? "File nascosti: nascosti" : "File nascosti: visibili");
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
        "Una riga per passo:\n  keys Ctrl+C\n  text Testo da digitare\n  wait 500\n  run notepad.exe\n  media PlayPause | volume Up | system Lock | window Close | browser NewTab | vscode Terminal | vs Build | npp Duplicate | word Bold | excel AutoSum | eclipse Build | outlook Reply | explorer NewFolder | terminal Clear | vlc PlayPause | teams Mute | meet Mute | powerpoint ShowNext";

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
