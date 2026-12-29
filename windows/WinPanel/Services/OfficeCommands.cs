using System;
using System.Runtime.InteropServices;
using System.Text;
using WinPanel.Model;

namespace WinPanel.Services;

/// <summary>Comandi per Word ed Excel. Le scorciatoie di Office cambiano con la lingua (in italiano il grassetto e'
/// Ctrl+G), quindi si usano i comandi interni della barra multifunzione (CommandBars.ExecuteMso, nomi idMso uguali in
/// tutte le lingue) o il modello a oggetti. L'applicazione si raggiunge dalla finestra del documento in primo piano
/// (AccessibleObjectFromWindow), con ripiego sulla tabella degli oggetti in esecuzione.</summary>
public static class OfficeCommands
{
    public enum App { Word, Excel, PowerPoint }

    /// <summary>Comando: "mso:Id" (ExecuteMso), "keys:..." (tasti uguali in tutte le lingue) o "om:Nome" (modello a oggetti).</summary>
    public static string Command(App app, string cmd) => app == App.PowerPoint ? cmd switch
    {
        "SlideNew" or "DuplicateSelectedSlides" or "SlideHide" or "SlideShowFromBeginning" or "SlideShowFromCurrent"
            or "Bold" or "Italic" or "Underline" or "AlignLeft" or "AlignCenter" or "AlignRight" or "FileSave"
            or "PictureInsertFromFile" or "TextBoxInsert" or "FontSizeIncrease" or "FontSizeDecrease" or "ClearFormatting"
            or "FormatPainter" or "ViewSlideSorterView" or "ViewNotesPageView" or "SlideReset" or "ReviewNewComment" => "mso:" + cmd,
        // durante la presentazione: modello a oggetti (SlideShowWindows)
        "ShowNext" or "ShowPrev" or "ShowFirst" or "ShowLast" or "ShowBlack" or "ShowWhite" or "ShowEnd" or "ShowPen" => "om:" + cmd,
        "Undo" => "keys:Ctrl+Z",
        "Redo" => "keys:Ctrl+Y",
        _ => throw new ArgumentException(cmd),
    } : app == App.Word ? cmd switch
    {
        "Bold" or "Italic" or "Underline" or "Strikethrough" or "Subscript" or "Superscript" or "ClearFormatting"
            or "FormatPainter" or "AlignLeft" or "AlignCenter" or "AlignRight" or "AlignJustify" or "Bullets" or "Numbering"
            or "ParagraphMarks" or "FileSave" or "FileSaveAs" or "FilePrintQuick" or "FilePrintPreview" or "HyperlinkInsert"
            or "FindDialog" or "ReplaceDialog" or "WordCount" or "ReviewTrackChanges" or "ReviewNewComment"
            or "PasteTextOnly" or "PictureInsertFromFile" or "PageBreakInsertWord" or "SpellingAndGrammar" => "mso:" + cmd,
        "FontBigger" => "mso:FontSizeIncreaseWord",
        "FontSmaller" => "mso:FontSizeDecreaseWord",
        "IndentMore" => "mso:IndentIncreaseWord",
        "IndentLess" => "mso:IndentDecreaseWord",
        "Highlight" => "mso:TextHighlightColorPicker",
        "ChangeCase" => "keys:Shift+F3",
        "Undo" => "keys:Ctrl+Z",
        "Redo" => "keys:Ctrl+Y",
        "Heading1" or "Heading2" or "Heading3" or "Normal" => "om:" + cmd,
        _ => throw new ArgumentException(cmd),
    } : cmd switch
    {
        "Bold" or "Italic" or "Underline" or "AutoSum" or "Filter" or "MergeCenter" or "WrapText" or "AccountingFormat"
            or "PercentStyle" or "CommaStyle" or "DecimalsIncrease" or "DecimalsDecrease" or "TableInsertExcel"
            or "FormatPainter" or "BordersAll" or "CalculateNow" or "FunctionWizard" or "PivotTableInsert" or "FileSave"
            or "AlignLeft" or "AlignCenter" or "AlignRight" or "PasteValues" or "ClearFormats" => "mso:" + cmd,
        "SortAsc" => "mso:SortAscendingExcel",
        "SortDesc" => "mso:SortDescendingExcel",
        "Undo" => "keys:Ctrl+Z",
        "Redo" => "keys:Ctrl+Y",
        // righe e colonne con il modello a oggetti: il comando della barra si e' dimostrato instabile
        "FreezePanes" or "FillDown" or "FillRight" or "AutoFit" or "NewSheet" or "SheetRowsInsert" or "SheetColumnsInsert"
            or "SheetRowsDelete" or "SheetColumnsDelete" => "om:" + cmd,
        _ => throw new ArgumentException(cmd),
    };

    public static void Run(App app, string cmd)
    {
        var c = Command(app, cmd);
        if (c.StartsWith("keys:"))
        {
            InputSim.SendCombo(c[5..]);
            return;
        }
        dynamic? a = GetApplication(app);
        if (a == null)
        {
            Log.Write(Loc.T($"{app}: nessun documento in primo piano", $"{app}: no document in the foreground"));
            return;
        }
        try
        {
            if (c.StartsWith("mso:"))
            {
                a.CommandBars.ExecuteMso(c[4..]);
                return;
            }
            switch (c[3..])
            {
                // stili predefiniti di Word con le costanti WdBuiltinStyle (indipendenti dalla lingua)
                case "Heading1": a.Selection.Style = -2; break;
                case "Heading2": a.Selection.Style = -3; break;
                case "Heading3": a.Selection.Style = -4; break;
                case "Normal": a.Selection.Style = -1; break;
                case "FreezePanes": a.ActiveWindow.FreezePanes = !(bool)a.ActiveWindow.FreezePanes; break;
                case "FillDown": a.Selection.FillDown(); break;
                case "FillRight": a.Selection.FillRight(); break;
                case "AutoFit": a.Selection.Columns.AutoFit(); break;
                case "NewSheet": a.ActiveWorkbook.Worksheets.Add(); break;
                case "SheetRowsInsert": a.Selection.EntireRow.Insert(); break;
                case "SheetColumnsInsert": a.Selection.EntireColumn.Insert(); break;
                case "SheetRowsDelete": a.Selection.EntireRow.Delete(); break;
                case "SheetColumnsDelete": a.Selection.EntireColumn.Delete(); break;
                default:
                    if (c[3..].StartsWith("Show")) SlideShow(a, c[3..]);
                    break;
            }
        }
        catch (COMException ex) when ((uint)ex.HResult is 0x80010001 or 0x8001010A)
        {
            Log.Write(Loc.T($"{app} è occupato (una cella in modifica o una finestra di dialogo aperta?)", $"{app} is busy (a cell being edited or a dialog open?)"));
        }
        catch (Exception ex)
        {
            // es. comando non disponibile nella situazione corrente
            Log.Write(Loc.T($"{app}: «{cmd}» non eseguito ({ex.Message})", $"{app}: “{cmd}” not run ({ex.Message})"));
        }
        finally
        {
            if (a != null) Marshal.ReleaseComObject(a);
        }
    }

    /// <summary>Controllo della presentazione in corso (stati: 1 in esecuzione, 3 schermo nero, 4 schermo bianco).</summary>
    static void SlideShow(dynamic a, string cmd)
    {
        if ((int)a.SlideShowWindows.Count == 0)
        {
            Log.Write(Loc.T("PowerPoint: nessuna presentazione in corso", "PowerPoint: no slide show running"));
            return;
        }
        dynamic view = a.SlideShowWindows[1].View;
        switch (cmd)
        {
            case "ShowNext": view.Next(); break;
            case "ShowPrev": view.Previous(); break;
            case "ShowFirst": view.First(); break;
            case "ShowLast": view.Last(); break;
            case "ShowBlack": view.State = (int)view.State == 3 ? 1 : 3; break;
            case "ShowWhite": view.State = (int)view.State == 4 ? 1 : 4; break;
            case "ShowEnd": view.Exit(); break;
            case "ShowPen": view.PointerType = (int)view.PointerType == 2 ? 1 : 2; break;   // penna / freccia
        }
    }

    // ------------------------------------------------------------------ accesso all'applicazione

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("oleacc.dll")]
    static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.IDispatch)] out object obj);
    [DllImport("ole32.dll", CharSet = CharSet.Unicode)] static extern int CLSIDFromProgID(string progId, out Guid clsid);
    [DllImport("oleaut32.dll")] static extern int GetActiveObject(ref Guid clsid, IntPtr reserved, [MarshalAs(UnmanagedType.IUnknown)] out object obj);

    delegate bool EnumProc(IntPtr h, IntPtr l);

    const uint OBJID_NATIVEOM = 0xFFFFFFF0;

    static object? GetApplication(App app)
    {
        // PowerPoint ha una sola istanza ed e' sempre registrata: si usa quella (anche durante la presentazione,
        // quando in primo piano c'e' la finestra a schermo intero)
        if (app == App.PowerPoint)
            return CLSIDFromProgID("PowerPoint.Application", out var pclsid) == 0 &&
                   GetActiveObject(ref pclsid, IntPtr.Zero, out var pobj) == 0 ? pobj : null;
        var docClass = app == App.Word ? "_WwG" : "EXCEL7";
        var fg = GetForegroundWindow();
        IntPtr doc = IntPtr.Zero;
        if (fg != IntPtr.Zero)
            EnumChildWindows(fg, (h, _) =>
            {
                var sb = new StringBuilder(64);
                GetClassName(h, sb, sb.Capacity);
                if (sb.ToString() != docClass) return true;
                doc = h;
                return false;
            }, IntPtr.Zero);
        if (doc != IntPtr.Zero)
        {
            var iid = new Guid("00020400-0000-0000-C000-000000000046");   // IDispatch
            if (AccessibleObjectFromWindow(doc, OBJID_NATIVEOM, ref iid, out var win) == 0 && win != null)
            {
                dynamic w = win;
                object application = w.Application;
                Marshal.ReleaseComObject(win);
                return application;
            }
        }
        // ripiego: istanza registrata (se la finestra in primo piano non e' un documento di Office)
        if (CLSIDFromProgID(app == App.Word ? "Word.Application" : "Excel.Application", out var clsid) == 0 &&
            GetActiveObject(ref clsid, IntPtr.Zero, out var obj) == 0)
            return obj;
        return null;
    }
}
