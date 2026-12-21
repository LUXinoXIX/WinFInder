using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FinderApp;

/// <summary>Premenovanie (F2). Označí názov bez prípony, ako Prieskumník. TODO: premenovanie priamo v riadku.</summary>
internal static class RenameDialog
{
    public static string? Ask(Window owner, string currentName, bool isDirectory, string? title = null,
        string? label = null, string? okText = null, bool validateName = true)
    {
        title ??= T("Premenovať");
        label ??= T("Nový názov:");
        okText ??= T("Premenovať");
        var box = new TextBox { Text = currentName, Margin = new Thickness(0, 8, 0, 14), Padding = new Thickness(6, 4, 6, 4) };
        var ok = new Button { Content = okText, IsDefault = true, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0), Style = (Style)owner.FindResource("AccentButton") };
        var cancel = new Button { Content = T("Zrušiť"), IsCancel = true, MinWidth = 80, Style = (Style)owner.FindResource("OutlineButton") };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = label });
        panel.Children.Add(box);
        panel.Children.Add(buttons);

        var dialog = new Window
        {
            FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Title = title,
            Owner = owner,
            Content = panel,
            Width = 380,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            FontFamily = owner.FontFamily,
            FontSize = 13,
        };
        dialog.SetResourceReference(Control.BackgroundProperty, "FinderContentBrush");
        dialog.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        ok.Click += (_, _) => dialog.DialogResult = true;
        dialog.Loaded += (_, _) =>
        {
            box.Focus();
            var stem = isDirectory ? currentName.Length : Path.GetFileNameWithoutExtension(currentName).Length;
            box.Select(0, stem > 0 ? stem : currentName.Length);
        };

        if (dialog.ShowDialog() != true) return null;
        var name = box.Text.Trim();
        if (name.Length == 0 || (validateName && name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
        {
            MessageBox.Show(owner, T("Názov nesmie byť prázdny ani obsahovať znaky \\ / : * ? \" < > |"), title,
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }
        return name;
    }
}
