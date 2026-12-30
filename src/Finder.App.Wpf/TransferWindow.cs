using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Finder.Core.Remote;

namespace FinderApp;

/// <summary>
/// Priebeh prenosu so serverom a tlačidlo Zrušiť. Ukáže sa, až keď prenos trvá dlhšie. Nemá vlastníka: zavretie okna
/// Findra prenos nepreruší.
/// </summary>
internal sealed class TransferWindow : Window
{
    private readonly CancellationTokenSource _cts = new();
    private readonly TextBlock _name = new() { TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 8) };
    private readonly ProgressBar _bar = new() { Height = 6, Maximum = 1, IsIndeterminate = true, Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _detail = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly Latest _latest = new();
    private bool _finished;

    /// <summary>Hlásenia chodia aj tisíckrát za sekundu; okno si berie len posledné.</summary>
    private sealed class Latest : IProgress<TransferProgress>
    {
        public volatile TransferProgress? Value;
        public void Report(TransferProgress value) => Value = value;
    }

    private TransferWindow(Window? over, string title)
    {
        ServerFields.Setup(this, null, title, 420);
        ShowInTaskbar = true;
        if (over is not null)
        {
            FontFamily = over.FontFamily;
            WindowStartupLocation = WindowStartupLocation.Manual;
            var bounds = over.WindowState == WindowState.Normal ? new Rect(over.Left, over.Top, over.ActualWidth, over.ActualHeight) : SystemParameters.WorkArea;
            Left = bounds.Left + Math.Max(0, (bounds.Width - Width) / 2);
            Top = bounds.Top + Math.Max(0, bounds.Height / 3);
        }
        _detail.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        var cancel = new Button { Content = T("Zrušiť"), IsCancel = true, MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Right, Style = (Style)FindResource("OutlineButton") };
        cancel.Click += (_, _) => Cancel();
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 15, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(_name);
        panel.Children.Add(_bar);
        panel.Children.Add(_detail);
        panel.Children.Add(cancel);
        Content = panel;
        _timer.Tick += (_, _) => ShowProgress();
    }

    private void Cancel()
    {
        _detail.Text = T("Ruší sa…");
        _timer.Stop();
        _cts.Cancel();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_finished)
        {
            // Zavretie = zrušiť; okno zmizne, až keď sa prenos naozaj zastaví.
            e.Cancel = true;
            Cancel();
        }
        base.OnClosing(e);
    }

    private void ShowProgress()
    {
        if (_latest.Value is not { } p) return;
        _name.Text = p.Name;
        _bar.IsIndeterminate = p.TotalBytes <= 0;
        if (p.TotalBytes > 0)
        {
            _bar.Value = Math.Clamp((double)p.Bytes / p.TotalBytes, 0, 1);
            _detail.Text = F("{0} z {1} · súbor {2} z {3}", MainWindow.FormatSize(Math.Min(p.Bytes, p.TotalBytes)), MainWindow.FormatSize(p.TotalBytes),
                Math.Min(p.FilesDone + 1, p.Files), p.Files);
        }
        else _detail.Text = p.Files > 0 ? Plural(p.Files, "{0} súbor", "{0} súbory", "{0} súborov") : "";
    }

    /// <summary>Spustí prácu mimo UI vlákna. Chyby a zrušenie (<see cref="OperationCanceledException"/>) idú volajúcemu.</summary>
    public static async Task<T> RunAsync<T>(Window? over, string title, Func<IProgress<TransferProgress>, CancellationToken, Task<T>> work)
    {
        var window = new TransferWindow(over, title);
        var task = Task.Run(() => work(window._latest, window._cts.Token));
        try
        {
            if (await Task.WhenAny(task, Task.Delay(600)) != task)
            {
                window.ShowProgress();
                window._timer.Start();
                window.Show();
            }
            return await task;
        }
        finally
        {
            window._finished = true;
            window._timer.Stop();
            window.Close();
            window._cts.Dispose();
        }
    }

    /// <summary>Ukážka pre screenshot.</summary>
    internal static TransferWindow Demo(Window over)
    {
        var window = new TransferWindow(over, T("Kopíruje sa na server")) { _finished = true };
        window._latest.Report(new TransferProgress("Video z porady.mp4", 2, 7, 183L << 20, 412L << 20));
        window.ShowProgress();
        window.Show();
        return window;
    }
}
