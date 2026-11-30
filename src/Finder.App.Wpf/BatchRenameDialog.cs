using System.Windows;
using System.Windows.Controls;
using Finder.Core.Operations;

namespace FinderApp;

/// <summary>„Premenovať N položiek…" ako vo Finderi: Nahradiť text / Pridať text / Formát (názov + číslo), s ukážkou.</summary>
internal static class BatchRenameDialog
{
    public static IReadOnlyList<string>? Ask(Window owner, IReadOnlyList<string> names, IReadOnlyList<bool> isDirectory, IReadOnlyList<string> siblings)
    {
        var mode = new ComboBox { Margin = new Thickness(0, 0, 0, 10), MinWidth = 200, HorizontalAlignment = HorizontalAlignment.Left };
        mode.Items.Add(T("Nahradiť text"));
        mode.Items.Add(T("Pridať text"));
        mode.Items.Add(T("Formát"));
        mode.SelectedIndex = 0;

        TextBox Box() => new() { Margin = new Thickness(0, 2, 0, 8), Padding = new Thickness(6, 4, 6, 4) };
        TextBlock Label(string text) => new() { Text = text };

        // Nahradiť
        var find = Box();
        var replace = Box();
        var replacePanel = new StackPanel();
        replacePanel.Children.Add(Label(T("Nájsť:")));
        replacePanel.Children.Add(find);
        replacePanel.Children.Add(Label(T("Nahradiť za:")));
        replacePanel.Children.Add(replace);

        // Pridať
        var addText = Box();
        var addWhere = new ComboBox { Margin = new Thickness(0, 2, 0, 8), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 160 };
        addWhere.Items.Add(T("za názov"));
        addWhere.Items.Add(T("pred názov"));
        addWhere.SelectedIndex = 0;
        var addPanel = new StackPanel { Visibility = Visibility.Collapsed };
        addPanel.Children.Add(Label(T("Text:")));
        addPanel.Children.Add(addText);
        addPanel.Children.Add(addWhere);

        // Formát
        var baseName = Box();
        baseName.Text = T("Súbor");
        var style = new ComboBox { Margin = new Thickness(0, 2, 8, 8), MinWidth = 150 };
        style.Items.Add(T("Názov a číslo (1)"));
        style.Items.Add(T("Názov a počítadlo (00001)"));
        style.SelectedIndex = 0;
        var where = new ComboBox { Margin = new Thickness(0, 2, 0, 8), MinWidth = 120 };
        where.Items.Add(T("číslo za názvom"));
        where.Items.Add(T("číslo pred názvom"));
        where.SelectedIndex = 0;
        var start = Box();
        start.Text = "1";
        start.Width = 80;
        start.HorizontalAlignment = HorizontalAlignment.Left;
        var formatRow = new StackPanel { Orientation = Orientation.Horizontal };
        formatRow.Children.Add(style);
        formatRow.Children.Add(where);
        var formatPanel = new StackPanel { Visibility = Visibility.Collapsed };
        formatPanel.Children.Add(formatRow);
        formatPanel.Children.Add(Label(T("Vlastný formát:")));
        formatPanel.Children.Add(baseName);
        formatPanel.Children.Add(Label(T("Začať číslom:")));
        formatPanel.Children.Add(start);

        var example = new TextBlock { Margin = new Thickness(0, 4, 0, 4), TextTrimming = TextTrimming.CharacterEllipsis };
        example.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        var error = new TextBlock { Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.IndianRed };

        var ok = new Button { Content = T("Premenovať"), IsDefault = true, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0), Style = (Style)owner.FindResource("AccentButton") };
        var cancel = new Button { Content = T("Zrušiť"), IsCancel = true, MinWidth = 80, Style = (Style)owner.FindResource("OutlineButton") };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = Plural(names.Count, "Premenovať {0} položku", "Premenovať {0} položky", "Premenovať {0} položiek"), FontWeight = FontWeights.SemiBold, FontSize = 15, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(mode);
        panel.Children.Add(replacePanel);
        panel.Children.Add(addPanel);
        panel.Children.Add(formatPanel);
        panel.Children.Add(example);
        panel.Children.Add(error);
        panel.Children.Add(buttons);

        IReadOnlyList<string> plan = names;
        void Update()
        {
            replacePanel.Visibility = mode.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            addPanel.Visibility = mode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            formatPanel.Visibility = mode.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            var options = mode.SelectedIndex switch
            {
                0 => new BatchRenameOptions(BatchRenameMode.Replace) { Find = find.Text, ReplaceWith = replace.Text },
                1 => new BatchRenameOptions(BatchRenameMode.Add) { Text = addText.Text, After = addWhere.SelectedIndex == 0 },
                _ => new BatchRenameOptions(BatchRenameMode.Format)
                {
                    BaseName = baseName.Text,
                    NumberStyle = style.SelectedIndex == 1 ? BatchNumberStyle.Counter : BatchNumberStyle.Index,
                    NumberAfter = where.SelectedIndex == 0,
                    StartAt = int.TryParse(start.Text, out var n) && n >= 0 ? n : 1,
                },
            };
            plan = BatchRename.Plan(names, isDirectory, options);
            example.Text = F("Príklad: {0}", plan[0]);
            var problem = BatchRename.Validate(names, plan, siblings);
            error.Text = problem ?? "";
            error.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
            ok.IsEnabled = problem is null;
        }
        foreach (var box in new[] { find, replace, addText, baseName, start }) box.TextChanged += (_, _) => Update();
        foreach (var combo in new[] { mode, addWhere, style, where }) combo.SelectionChanged += (_, _) => Update();

        var dialog = new Window
        {
            FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Title = T("Premenovať položky"),
            Owner = owner,
            Content = panel,
            Width = 440,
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
            Update();
            find.Focus();
        };
        return dialog.ShowDialog() == true ? plan : null;
    }
}
