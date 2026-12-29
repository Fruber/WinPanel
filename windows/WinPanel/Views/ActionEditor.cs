using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Win32;
using WinPanel.Model;
using WinPanel.Services;

namespace WinPanel.Views;

/// <summary>Editor di un'azione: tipo e campi specifici, costruito da codice.</summary>
public sealed class ActionEditor : StackPanel
{
    readonly ActionDef _a;
    readonly ComboBox _type = new();
    readonly StackPanel _fields = new();
    public event Action? Changed;
    public event Action<string>? FileChosen;   // percorso scelto con "Sfoglia" (per icona ed etichetta automatiche)

    static readonly (ActionType T, string Label)[] Types =
    {
        (ActionType.None, Loc.T("Nessuna", "None")), (ActionType.Hotkey, Loc.T("Combinazione di tasti", "Key combination")), (ActionType.Clipboard, Loc.T("Modifica (copia, incolla...)", "Edit (copy, paste...)")),
        (ActionType.Launch, Loc.T("Avvia programma", "Launch program")), (ActionType.Url, Loc.T("Apri indirizzo web / URI", "Open web address / URI")), (ActionType.Folder, Loc.T("Apri cartella o file", "Open folder or file")),
        (ActionType.Media, Loc.T("Multimediale", "Media")), (ActionType.Volume, "Volume"), (ActionType.Mic, Loc.T("Microfono", "Microphone")),
        (ActionType.System, Loc.T("Sistema", "System")), (ActionType.Window, Loc.T("Finestre e schede", "Windows and tabs")), (ActionType.Browser, "Browser"), (ActionType.VsCode, "Visual Studio Code"), (ActionType.VisualStudio, "Visual Studio"), (ActionType.NotepadPP, "Notepad++"), (ActionType.Word, "Word"), (ActionType.Excel, "Excel"), (ActionType.Eclipse, "Eclipse / STM32CubeIDE"), (ActionType.Outlook, "Outlook"), (ActionType.Explorer, Loc.T("Esplora file", "File Explorer")), (ActionType.Terminal, Loc.T("Terminale", "Terminal")), (ActionType.Vlc, "VLC"), (ActionType.Teams, "Microsoft Teams"), (ActionType.Meet, "Google Meet"), (ActionType.PowerPoint, "PowerPoint"), (ActionType.Text, Loc.T("Digita testo", "Type text")),
        (ActionType.Command, Loc.T("Comando PowerShell", "PowerShell command")), (ActionType.Macro, Loc.T("Macro (sequenza)", "Macro (sequence)")),
    };

    public ActionEditor(ActionDef a)
    {
        _a = a;
        foreach (var (t, l) in Types) _type.Items.Add(new ComboBoxItem { Content = l, Tag = t });
        _type.SelectedIndex = Array.FindIndex(Types, x => x.T == a.Type);
        _type.SelectionChanged += (_, _) =>
        {
            var nt = (ActionType)((ComboBoxItem)_type.SelectedItem).Tag;
            if (nt == _a.Type) return;
            _a.Type = nt;
            _a.Keys = ActionRunner.SubCommands.FirstOrDefault(s => s.Type == nt).Key ?? "";
            if (nt == ActionType.Hotkey) _a.Keys = "";
            BuildFields();
            Changed?.Invoke();
        };
        Children.Add(_type);
        _fields.Margin = new Thickness(0, 6, 0, 0);
        Children.Add(_fields);
        BuildFields();
    }

    static TextBlock Caption(string t) => new() { Text = t, Style = (Style)Application.Current.Resources["Caption"] };

    TextBox Box(string value, Action<string> set, bool multi = false)
    {
        var tb = new TextBox { Text = value };
        if (multi)
        {
            tb.AcceptsReturn = true;
            tb.TextWrapping = TextWrapping.Wrap;
            tb.MinHeight = 70;
            tb.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }
        tb.TextChanged += (_, _) => { set(tb.Text); Changed?.Invoke(); };
        return tb;
    }

    CheckBox Check(string text, bool value, Action<bool> set)
    {
        var cb = new CheckBox { Content = text, IsChecked = value };
        cb.Click += (_, _) => { set(cb.IsChecked == true); Changed?.Invoke(); };
        return cb;
    }

    void BuildFields()
    {
        _fields.Children.Clear();
        switch (_a.Type)
        {
            case ActionType.Hotkey:
                _fields.Children.Add(Caption(Loc.T("TASTI (es. Ctrl+Shift+S, Win+E, Alt+F4)", "KEYS (e.g. Ctrl+Shift+S, Win+E, Alt+F4)")));
                var keys = Box(_a.Keys, v => _a.Keys = v);
                var rec = new ToggleButton
                {
                    Content = Loc.T("Registra", "Record"), Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 4, 10, 4),
                    Foreground = (System.Windows.Media.Brush)Application.Current.Resources["Fg"],
                    Background = (System.Windows.Media.Brush)Application.Current.Resources["Panel2"],
                    ToolTip = Loc.T("Premi la combinazione sulla tastiera mentre è attivo", "Press the combination on the keyboard while active"),
                };
                keys.PreviewKeyDown += (s, e) =>
                {
                    if (rec.IsChecked != true) return;
                    e.Handled = true;
                    var k = e.Key == Key.System ? e.SystemKey : e.Key;
                    if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
                        return;
                    var name = KeyName(k);
                    if (name == null) return;
                    var parts = new List<string>();
                    var m = Keyboard.Modifiers;
                    if (m.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
                    if (m.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
                    if (m.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
                    if (m.HasFlag(ModifierKeys.Windows) || Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) parts.Add("Win");
                    parts.Add(name);
                    keys.Text = string.Join("+", parts);
                    rec.IsChecked = false;
                };
                var row = new DockPanel();
                DockPanel.SetDock(rec, Dock.Right);
                row.Children.Add(rec);
                row.Children.Add(keys);
                _fields.Children.Add(row);
                _fields.Children.Add(new TextBlock
                {
                    Text = Loc.T("Più combinazioni separate da spazio vengono premute in sequenza.", "Several combinations separated by spaces are pressed in sequence."),
                    Foreground = (System.Windows.Media.Brush)Application.Current.Resources["Muted"], FontSize = 11,
                    TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0),
                });
                break;

            case ActionType.Text:
                _fields.Children.Add(Caption(Loc.T("TESTO DA DIGITARE", "TEXT TO TYPE")));
                _fields.Children.Add(Box(_a.Text, v => _a.Text = v, true));
                break;

            case ActionType.Launch:
                _fields.Children.Add(Caption(Loc.T("PROGRAMMA O FILE", "PROGRAM OR FILE")));
                _fields.Children.Add(PathRow(_a.Path, v => _a.Path = v,
                    Loc.T("Programmi e collegamenti", "Programs and shortcuts") + "|*.exe;*.lnk;*.bat;*.cmd;*.ps1;*.msc|" + Loc.T("Tutti i file", "All files") + "|*.*"));
                _fields.Children.Add(Caption(Loc.T("ARGOMENTI", "ARGUMENTS")));
                _fields.Children.Add(Box(_a.Args, v => _a.Args = v));
                _fields.Children.Add(Caption(Loc.T("CARTELLA DI LAVORO (FACOLTATIVA)", "WORKING FOLDER (OPTIONAL)")));
                _fields.Children.Add(Box(_a.WorkDir, v => _a.WorkDir = v));
                _fields.Children.Add(Check(Loc.T("Se è già aperto portalo in primo piano", "If already open, bring it to the front"), _a.FocusIfRunning, v => _a.FocusIfRunning = v));
                _fields.Children.Add(Check(Loc.T("Esegui come amministratore", "Run as administrator"), _a.RunAsAdmin, v => _a.RunAsAdmin = v));
                break;

            case ActionType.Url:
                _fields.Children.Add(Caption(Loc.T("INDIRIZZO (https://, mailto:, ms-settings:, shell:...)", "ADDRESS (https://, mailto:, ms-settings:, shell:...)")));
                _fields.Children.Add(Box(_a.Path, v => _a.Path = v));
                break;

            case ActionType.Folder:
                _fields.Children.Add(Caption(Loc.T("CARTELLA O FILE", "FOLDER OR FILE")));
                _fields.Children.Add(PathRow(_a.Path, v => _a.Path = v, null));
                break;

            case ActionType.Command:
                _fields.Children.Add(Caption(Loc.T("COMANDO POWERSHELL", "POWERSHELL COMMAND")));
                _fields.Children.Add(Box(_a.Path, v => _a.Path = v, true));
                _fields.Children.Add(Check(Loc.T("Esegui come amministratore", "Run as administrator"), _a.RunAsAdmin, v => _a.RunAsAdmin = v));
                break;

            case ActionType.Macro:
                _fields.Children.Add(Caption(Loc.T("PASSI", "STEPS")));
                var mb = Box(_a.Text, v => _a.Text = v, true);
                mb.MinHeight = 110;
                mb.FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas");
                _fields.Children.Add(mb);
                _fields.Children.Add(new TextBlock
                {
                    Text = ActionRunner.MacroHelp, FontSize = 11, TextWrapping = TextWrapping.Wrap,
                    Foreground = (System.Windows.Media.Brush)Application.Current.Resources["Muted"], Margin = new Thickness(0, 4, 0, 0),
                });
                break;

            case ActionType.Media:
            case ActionType.Volume:
            case ActionType.Mic:
            case ActionType.System:
            case ActionType.Clipboard:
            case ActionType.Window:
            case ActionType.Browser:
            case ActionType.VsCode:
            case ActionType.VisualStudio:
            case ActionType.NotepadPP:
            case ActionType.Word:
            case ActionType.Excel:
            case ActionType.Eclipse:
            case ActionType.Outlook:
            case ActionType.Explorer:
            case ActionType.Terminal:
            case ActionType.Vlc:
            case ActionType.Teams:
            case ActionType.Meet:
            case ActionType.PowerPoint:
                var sub = new ComboBox();
                foreach (var s in ActionRunner.SubCommands.Where(s => s.Type == _a.Type))
                    sub.Items.Add(new ComboBoxItem { Content = s.Label, Tag = s.Key });
                sub.SelectedItem = sub.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == _a.Keys) ?? sub.Items[0];
                _a.Keys = (string)((ComboBoxItem)sub.SelectedItem).Tag;
                sub.SelectionChanged += (_, _) =>
                {
                    _a.Keys = (string)((ComboBoxItem)sub.SelectedItem).Tag;
                    BuildValue();
                    Changed?.Invoke();
                };
                _fields.Children.Add(Caption(Loc.T("COMANDO", "COMMAND")));
                _fields.Children.Add(sub);
                _valueHost = new StackPanel();
                _fields.Children.Add(_valueHost);
                BuildValue();
                break;
        }
    }

    StackPanel? _valueHost;

    void BuildValue()
    {
        if (_valueHost == null) return;
        _valueHost.Children.Clear();
        if (_a.Type == ActionType.Volume && _a.Keys is "Set" or "Up" or "Down")
        {
            _valueHost.Children.Add(Caption(_a.Keys == "Set" ? "VOLUME (0-100)" : Loc.T("PASSO (vuoto = 5)", "STEP (empty = 5)")));
            _valueHost.Children.Add(Box(_a.Value == 0 ? "" : _a.Value.ToString(), v => _a.Value = int.TryParse(v, out var n) ? Math.Clamp(n, 0, 100) : 0));
        }
    }

    UIElement PathRow(string value, Action<string> set, string? filter)
    {
        var tb = Box(value, set);
        var browse = new Button { Content = Loc.T("Sfoglia...", "Browse..."), Margin = new Thickness(6, 0, 0, 0) };
        browse.Click += (_, _) =>
        {
            string? chosen = null;
            if (filter == null)
            {
                var d = new OpenFolderDialog { Title = Loc.T("Scegli una cartella", "Choose a folder") };
                if (d.ShowDialog() == true) chosen = d.FolderName;
            }
            else
            {
                var d = new OpenFileDialog { Filter = filter, DereferenceLinks = false };
                if (d.ShowDialog() == true) chosen = d.FileName;
            }
            if (chosen == null) return;
            tb.Text = chosen;
            FileChosen?.Invoke(chosen);
        };
        var row = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(browse);
        row.Children.Add(tb);
        return row;
    }

    static string? KeyName(Key k)
    {
        if (k >= Key.A && k <= Key.Z) return k.ToString();
        if (k >= Key.D0 && k <= Key.D9) return ((char)('0' + (k - Key.D0))).ToString();
        if (k >= Key.F1 && k <= Key.F24) return k.ToString();
        if (k >= Key.NumPad0 && k <= Key.NumPad9) return "num" + (k - Key.NumPad0);
        return k switch
        {
            Key.Return => "Enter", Key.Escape => "Esc", Key.Space => "Space", Key.Tab => "Tab", Key.Back => "Backspace",
            Key.Delete => "Delete", Key.Insert => "Insert", Key.Home => "Home", Key.End => "End", Key.PageUp => "PageUp",
            Key.PageDown => "PageDown", Key.Left => "Left", Key.Right => "Right", Key.Up => "Up", Key.Down => "Down",
            Key.Snapshot => "PrintScreen", Key.OemPlus => "plus", Key.OemMinus => "minus", Key.OemComma => "comma",
            Key.OemPeriod => "period", Key.Add => "add", Key.Subtract => "subtract", Key.Multiply => "multiply",
            Key.Divide => "divide", Key.Pause => "Pause", Key.Apps => "Apps",
            _ => null,
        };
    }
}
