using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace FinderApp;

/// <summary>Okienko s postupom dlhšej práce (balenie, rozbalenie, prevod) s tlačidlom Zrušiť. Krátka práca ho ani neukáže.</summary>
internal static class ProgressDialog
{
    /// <summary>Spustí prácu; okno Findra ostane použiteľné. Zrušenie vyhodí <see cref="OperationCanceledException"/>.</summary>
    public static async Task<TResult> RunAsync<TResult>(Window owner, string text, bool percent, Func<IProgress<double>, CancellationToken, Task<TResult>> work)
    {
        using var cancel = new CancellationTokenSource();
        var bar = new ProgressBar { Height = 4, Minimum = 0, Maximum = 1, IsIndeterminate = !percent, BorderThickness = new Thickness(0), Margin = new Thickness(0, 12, 0, 16) };
        bar.SetResourceReference(Control.ForegroundProperty, "FinderAccentBrush");
        bar.SetResourceReference(Control.BackgroundProperty, "FinderBorderBrush");
        var stop = new Button { Content = T("Zrušiť"), IsCancel = true, MinWidth = 90, HorizontalAlignment = HorizontalAlignment.Right, Style = (Style)owner.FindResource("OutlineButton") };
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(bar);
        panel.Children.Add(stop);
        var window = Dialogs.Create(owner, MainWindow.AppName, panel);

        var finished = false;
        void Cancel()
        {
            stop.IsEnabled = false;
            cancel.Cancel();
        }
        stop.Click += (_, _) => Cancel();
        window.Closing += (_, e) =>
        {
            if (finished) return;
            e.Cancel = true;   // zavrie sa, až keď práca naozaj skončí
            Cancel();
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!finished && owner.IsVisible) window.Show();
        };
        timer.Start();
        try
        {
            return await work(new Progress<double>(value => bar.Value = value), cancel.Token);
        }
        finally
        {
            finished = true;
            timer.Stop();
            window.Close();
        }
    }
}

/// <summary>Otázka na heslo archívu. Null = zrušené.</summary>
internal static class PasswordDialog
{
    public static string? Ask(Window owner, string archive, bool wrong)
    {
        var box = new PasswordBox { Margin = new Thickness(0, 8, 0, 14), Padding = new Thickness(6, 4, 6, 4) };
        var ok = new Button { Content = T("Rozbaliť"), IsDefault = true, IsEnabled = false, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0), Style = (Style)owner.FindResource("AccentButton") };
        var cancel = new Button { Content = T("Zrušiť"), IsCancel = true, MinWidth = 80, Style = (Style)owner.FindResource("OutlineButton") };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock
        {
            Text = wrong ? F("Heslo k archívu „{0}“ nesedí. Skúste to znova:", archive) : F("Archív „{0}“ je chránený heslom. Zadajte ho:", archive),
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        var window = Dialogs.Create(owner, T("Heslo archívu"), panel);
        box.PasswordChanged += (_, _) => ok.IsEnabled = box.Password.Length > 0;
        ok.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) => box.Focus();
        return window.ShowDialog() == true ? box.Password : null;
    }
}

internal static class Dialogs
{
    public static Window Create(Window owner, string title, UIElement content)
    {
        var window = new Window
        {
            FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Title = title,
            Owner = owner,
            Content = content,
            Width = 380,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            FontFamily = owner.FontFamily,
            FontSize = 13,
        };
        window.SetResourceReference(Control.BackgroundProperty, "FinderContentBrush");
        window.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        return window;
    }
}
