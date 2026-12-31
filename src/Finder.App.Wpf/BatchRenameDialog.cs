using System.Windows;
using System.Windows.Controls;
using Finder.Core.Operations;

namespace FinderApp;

/// <summary>„Premenovať N položiek…" ako vo Finderi: Nahradiť text / Pridať text / Formát (názov + číslo), s ukážkou.</summary>
internal static class BatchRenameDialog
{
    /// <summary>Naposledy použité nastavenie, kým Finder beží (ďalšie premenovanie začne rovnako).</summary>
    private static BatchRenameOptions? _last;

    /// <param name="dates">Dátumy položiek (odfotenia, inak zmeny); čítajú sa až pri režime Dátum.</param>
    public static IReadOnlyList<string>? Ask(Window owner, IReadOnlyList<string> names, IReadOnlyList<bool> isDirectory, IReadOnlyList<string> siblings, Func<Task<IReadOnlyList<DateTime>>> dates)
    {
        var dialog = Create(owner, names, isDirectory, siblings, dates, _last, out var result);
        if (dialog.ShowDialog() != true) return null;
        (var plan, _last) = result();
        return plan;
    }

    internal static Window Create(Window owner, IReadOnlyList<string> names, IReadOnlyList<bool> isDirectory, IReadOnlyList<string> siblings,
        Func<Task<IReadOnlyList<DateTime>>> dates, BatchRenameOptions? initial, out Func<(IReadOnlyList<string> Plan, BatchRenameOptions Options)> result)
    {
        var mode = new ComboBox { Margin = new Thickness(0, 0, 0, 10), MinWidth = 200, HorizontalAlignment = HorizontalAlignment.Left };
        mode.Items.Add(T("Nahradiť text"));
        mode.Items.Add(T("Pridať text"));
        mode.Items.Add(T("Formát"));
        mode.Items.Add(T("Dátum"));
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
        var regex = new CheckBox { Content = T("Regulárny výraz (v náhrade $1, $2…)"), Margin = new Thickness(0, 0, 0, 8) };
        regex.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        replacePanel.Children.Add(regex);

        // Dátum
        var dateStyle = new ComboBox { Margin = new Thickness(0, 2, 0, 8), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 220 };
        dateStyle.Items.Add(T("dátum a pôvodný názov"));
        dateStyle.Items.Add(T("dátum a čas bez názvu"));
        dateStyle.SelectedIndex = 0;
        var dateNote = new TextBlock { Text = T("Pri fotkách je to dátum odfotenia, inak dátum zmeny."), TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 8) };
        dateNote.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        var datePanel = new StackPanel { Visibility = Visibility.Collapsed };
        datePanel.Children.Add(dateStyle);
        datePanel.Children.Add(dateNote);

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
        panel.Children.Add(datePanel);
        panel.Children.Add(example);
        panel.Children.Add(error);
        panel.Children.Add(buttons);

        if (initial is not null)
        {
            mode.SelectedIndex = (int)initial.Mode;
            (find.Text, replace.Text, regex.IsChecked) = (initial.Find, initial.ReplaceWith, initial.Regex);
            (addText.Text, addWhere.SelectedIndex) = (initial.Text, initial.After ? 0 : 1);
            if (initial.BaseName.Length > 0) baseName.Text = initial.BaseName;
            (style.SelectedIndex, where.SelectedIndex, start.Text) = (initial.NumberStyle == BatchNumberStyle.Counter ? 1 : 0, initial.NumberAfter ? 0 : 1, initial.StartAt.ToString());
            dateStyle.SelectedIndex = initial.KeepName ? 0 : 1;
        }

        IReadOnlyList<string> plan = names;
        BatchRenameOptions? current = null;
        IReadOnlyList<DateTime>? known = null;
        var loading = false;
        async void LoadDates()
        {
            if (loading) return;
            loading = true;
            known = await dates();
            Update();
        }
        void Update()
        {
            replacePanel.Visibility = mode.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
            addPanel.Visibility = mode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            formatPanel.Visibility = mode.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            datePanel.Visibility = mode.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
            // Nastavenia všetkých režimov spolu, aby si ich ďalšie premenovanie pamätalo.
            var options = current = new BatchRenameOptions((BatchRenameMode)mode.SelectedIndex)
            {
                Find = find.Text,
                ReplaceWith = replace.Text,
                Regex = regex.IsChecked == true,
                Text = addText.Text,
                After = addWhere.SelectedIndex == 0,
                BaseName = baseName.Text,
                NumberStyle = style.SelectedIndex == 1 ? BatchNumberStyle.Counter : BatchNumberStyle.Index,
                NumberAfter = where.SelectedIndex == 0,
                StartAt = int.TryParse(start.Text, out var n) && n >= 0 ? n : 1,
                KeepName = dateStyle.SelectedIndex == 0,
            };
            if (options.Mode == BatchRenameMode.Date && known is null)
            {
                example.Text = T("Načítava sa…");
                error.Visibility = Visibility.Collapsed;
                ok.IsEnabled = false;
                LoadDates();
                return;
            }
            plan = BatchRename.Plan(names, isDirectory, options, known);
            example.Text = F("Príklad: {0}", plan[0]);
            var problem = BatchRename.Problem(options) ?? BatchRename.Validate(names, plan, siblings);
            error.Text = problem ?? "";
            error.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
            ok.IsEnabled = problem is null;
        }
        foreach (var box in new[] { find, replace, addText, baseName, start }) box.TextChanged += (_, _) => Update();
        foreach (var combo in new[] { mode, addWhere, style, where, dateStyle }) combo.SelectionChanged += (_, _) => Update();

        regex.Click += (_, _) => Update();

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
        result = () => (plan, current!);
        return dialog;
    }
}
