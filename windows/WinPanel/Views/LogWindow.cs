using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WinPanel.Model;

namespace WinPanel.Views;

/// <summary>Log dell'app e del pannello (righe "[pannello]").</summary>
public sealed class LogWindow : Window
{
    readonly TextBox _box = new()
    {
        IsReadOnly = true, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        TextWrapping = TextWrapping.NoWrap, Margin = new Thickness(10),
    };

    public LogWindow()
    {
        Title = WinPanel.Model.Loc.T("Log di WinPanel", "WinPanel log");
        Width = 900;
        Height = 520;
        Background = (Brush)Application.Current.Resources["Bg"];
        Content = _box;
        _box.Text = string.Join(Environment.NewLine, Log.Snapshot()) + Environment.NewLine;
        _box.ScrollToEnd();
        Log.Added += OnAdded;
        Closed += (_, _) => Log.Added -= OnAdded;
    }

    void OnAdded(string line) => Dispatcher.BeginInvoke(() =>
    {
        _box.AppendText(line + Environment.NewLine);
        _box.ScrollToEnd();
    });
}
