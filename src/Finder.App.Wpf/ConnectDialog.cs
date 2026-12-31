using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Finder.Core.Remote;
using Finder.Shell;
using Path = System.IO.Path;

namespace FinderApp;

/// <summary>Spoločné prvky okien na pripojenie k serveru.</summary>
internal static class ServerFields
{
    public static TextBox Box(string text = "") => new() { Text = text, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 2, 0, 8) };

    /// <summary>Technický údaj (adresa, cesta, port) sa aj v hebrejčine a arabčine píše zľava doprava.</summary>
    public static TextBox CodeBox(string text = "")
    {
        var box = Box(text);
        box.FlowDirection = FlowDirection.LeftToRight;
        return box;
    }

    public static PasswordBox Secret(string password = "") => new() { Password = password, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 2, 0, 8), FlowDirection = FlowDirection.LeftToRight };

    public static TextBlock Label(string text, UIElement? target = null)
    {
        var label = new TextBlock { Text = text };
        if (target is not null) AutomationPropertiesHelper.SetName(target, text.TrimEnd(':'));
        return label;
    }

    public static TextBlock Note(string text)
    {
        var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 0, 0, 10) };
        note.SetResourceReference(TextBlock.ForegroundProperty, "FinderTextSecondaryBrush");
        return note;
    }

    /// <summary>Upozornenie alebo rada k protokolu.</summary>
    public static string? ProtocolNote(RemoteProtocol protocol) => protocol switch
    {
        RemoteProtocol.Ftp => T("Pozor: FTP neposiela heslo ani súbory šifrovane. Ak to server vie, použite SFTP alebo FTPS."),
        RemoteProtocol.Dav => T("Pozor: WebDAV cez HTTP neposiela heslo ani súbory šifrovane. Ak to server vie, použite HTTPS."),
        RemoteProtocol.Davs => T("Pre Nextcloud a ownCloud stačí adresa servera. Pri dvojfázovom prihlásení použite heslo aplikácie."),
        _ => null,
    };

    public static TextBlock Error() => new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.IndianRed, Margin = new Thickness(0, 2, 0, 10), Visibility = Visibility.Collapsed };

    public static CheckBox Check(string text, bool on)
    {
        var check = new CheckBox { Content = text, IsChecked = on, Margin = new Thickness(0, 2, 0, 6) };
        check.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
        return check;
    }

    /// <summary>Riadok so súborom kľúča SSH a tlačidlom na jeho výber.</summary>
    public static DockPanel KeyRow(Window window, TextBox box)
    {
        var browse = new Button { Content = T("Vybrať…"), MinWidth = 80, Margin = new Thickness(8, 2, 0, 8), Style = (Style)window.FindResource("OutlineButton") };
        browse.Click += (_, _) =>
        {
            var ssh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = T("Súkromný kľúč SSH"), Filter = T("Všetky súbory") + "|*.*" };
            if (Directory.Exists(ssh)) dialog.InitialDirectory = ssh;
            if (dialog.ShowDialog(window) == true) box.Text = dialog.FileName;
        };
        var row = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(browse);
        row.Children.Add(box);
        return row;
    }

    public static void Setup(Window window, Window? owner, string title, double width)
    {
        window.FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        window.Title = title;
        window.Width = width;
        window.SizeToContent = SizeToContent.Height;
        window.ResizeMode = ResizeMode.NoResize;
        window.ShowInTaskbar = false;
        window.FontSize = 13;
        window.WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        if (owner is not null)
        {
            window.Owner = owner;
            window.FontFamily = owner.FontFamily;
        }
        window.SetResourceReference(Control.BackgroundProperty, "FinderContentBrush");
        window.SetResourceReference(Control.ForegroundProperty, "FinderTextBrush");
    }

    public static StackPanel Buttons(Window window, Button ok, Button cancel)
    {
        ok.Style = (Style)window.FindResource("AccentButton");
        cancel.Style = (Style)window.FindResource("OutlineButton");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        return buttons;
    }
}

/// <summary>Pripojiť sa k serveru (Ctrl+K): protokol, adresa, prihlásenie. Zavrie sa až po úspešnom pripojení.</summary>
internal sealed class ConnectDialog : Window
{
    private static readonly RemoteProtocol[] Protocols = { RemoteProtocol.Sftp, RemoteProtocol.Ftps, RemoteProtocol.Davs, RemoteProtocol.Ftp, RemoteProtocol.Dav };

    private readonly RemoteServer? _edited;
    private readonly ComboBox _protocol = new() { Margin = new Thickness(0, 2, 0, 8) };
    private readonly TextBox _host = ServerFields.CodeBox();
    private readonly TextBox _port = ServerFields.CodeBox();
    private readonly TextBox _user = ServerFields.CodeBox();
    private readonly PasswordBox _password = ServerFields.Secret();
    private readonly TextBox _key = ServerFields.CodeBox();
    private readonly TextBox _folder = ServerFields.CodeBox();
    private readonly TextBox _name = ServerFields.Box();
    private readonly TextBlock _passwordLabel = ServerFields.Label(T("Heslo:"));
    private readonly TextBlock _warning = ServerFields.Note("");
    private readonly TextBlock _error = ServerFields.Error();
    private readonly CheckBox _save;
    private readonly CheckBox _remember;
    private readonly StackPanel _keyPanel = new();
    private readonly StackPanel _fields = new();
    private readonly Button _ok = new() { Content = T("Pripojiť"), IsDefault = true, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0) };
    private CancellationTokenSource? _connecting;
    private bool _updating;

    /// <summary>Priečinok, ktorý sa má po pripojení otvoriť (cesta Findra).</summary>
    public string? ResultPath { get; private set; }

    /// <param name="edited">Uložený server na úpravu, null = nové pripojenie.</param>
    /// <param name="address">Predvyplnená adresa (z adresného riadka).</param>
    public ConnectDialog(Window? owner, RemoteServer? edited = null, string? address = null)
    {
        _edited = edited;
        ServerFields.Setup(this, owner, edited is null ? T("Pripojiť sa k serveru") : T("Upraviť server"), 440);
        _save = ServerFields.Check(T("Uložiť server do ľavého panela"), true);
        _remember = ServerFields.Check(T("Zapamätať heslo (v Správcovi poverení Windowsu)"), false);
        if (edited is not null) _save.Visibility = Visibility.Collapsed;

        _protocol.Items.Add(T("SFTP (cez SSH, šifrované)"));
        _protocol.Items.Add(T("FTPS (FTP so šifrovaním TLS)"));
        _protocol.Items.Add(T("WebDAV (cez HTTPS, šifrované)"));
        _protocol.Items.Add(T("FTP (nešifrované)"));
        _protocol.Items.Add(T("WebDAV (cez HTTP, nešifrované)"));

        var hostRow = new Grid();
        hostRow.ColumnDefinitions.Add(new ColumnDefinition());
        hostRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
        var hostPanel = Field(T("Server:"), _host);
        var portPanel = Field(T("Port:"), _port);
        portPanel.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(portPanel, 1);
        hostRow.Children.Add(hostPanel);
        hostRow.Children.Add(portPanel);

        _keyPanel.Children.Add(ServerFields.Label(T("Súkromný kľúč SSH (nepovinné):"), _key));
        _keyPanel.Children.Add(ServerFields.KeyRow(this, _key));

        _fields.Children.Add(Field(T("Protokol:"), _protocol));
        _fields.Children.Add(_warning);
        _fields.Children.Add(hostRow);
        _fields.Children.Add(Field(T("Používateľ:"), _user));
        _fields.Children.Add(_passwordLabel);
        _fields.Children.Add(_password);
        _fields.Children.Add(_keyPanel);
        _fields.Children.Add(Field(T("Priečinok na serveri (prázdne = domovský):"), _folder));
        _fields.Children.Add(Field(T("Názov v ľavom paneli (nepovinné):"), _name));
        _fields.Children.Add(_save);
        _fields.Children.Add(_remember);

        var cancel = new Button { Content = T("Zrušiť"), IsCancel = true, MinWidth = 80 };
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(_fields);
        panel.Children.Add(_error);
        panel.Children.Add(ServerFields.Buttons(this, _ok, cancel));
        Content = panel;

        if ((edited?.Path ?? address) is { } path && RemotePath.Parse(path) is { } parsed)
        {
            Fill(parsed.Address, parsed.ServerPath);
            _name.Text = edited?.Name ?? "";
            _key.Text = edited?.KeyFile ?? "";
            if (App.Options.ScreenshotPath is null && CredentialStore.Read(parsed.Address.Key) is { } saved)
            {
                _password.Password = saved;
                _remember.IsChecked = true;
            }
        }
        else
        {
            _protocol.SelectedIndex = 0;
            _port.Text = "22";
        }
        UpdateFields();

        _protocol.SelectionChanged += (_, _) => OnProtocolChanged();
        _host.TextChanged += (_, _) => OnHostChanged();
        _key.TextChanged += (_, _) => UpdateFields();
        _ok.Click += async (_, _) => await ConnectAsync();
        cancel.Click += (_, _) => _connecting?.Cancel();
        Closed += (_, _) => _connecting?.Cancel();
        Loaded += (_, _) => ((UIElement)(_host.Text.Length == 0 ? _host : _user.Text.Length == 0 ? _user : _password)).Focus();
    }

    private static StackPanel Field(string label, Control control)
    {
        var panel = new StackPanel();
        panel.Children.Add(ServerFields.Label(label, control));
        panel.Children.Add(control);
        return panel;
    }

    private RemoteProtocol Protocol => Protocols[Math.Max(0, _protocol.SelectedIndex)];
    private RemoteProtocol _lastProtocol = RemoteProtocol.Sftp;

    private void Fill(RemoteAddress address, string folder)
    {
        _updating = true;
        _protocol.SelectedIndex = Array.IndexOf(Protocols, address.Protocol);
        _lastProtocol = address.Protocol;
        _host.Text = address.Host;
        _port.Text = address.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (address.User.Length > 0) _user.Text = address.User;
        _folder.Text = folder == "/" && _edited is null ? "" : folder;
        _updating = false;
    }

    private void OnProtocolChanged()
    {
        if (_updating) return;
        // Port prepnúť len vtedy, keď ho používateľ nezmenil.
        if (_port.Text.Trim() is "" || _port.Text.Trim() == RemoteAddress.DefaultPort(_lastProtocol).ToString(System.Globalization.CultureInfo.InvariantCulture))
            _port.Text = RemoteAddress.DefaultPort(Protocol).ToString(System.Globalization.CultureInfo.InvariantCulture);
        _lastProtocol = Protocol;
        UpdateFields();
    }

    /// <summary>Do poľa Server sa dá vložiť celá adresa sftp://meno@server/priečinok alebo adresa WebDAV z Nextcloudu (https://…).</summary>
    private void OnHostChanged()
    {
        if (_updating || !_host.Text.Contains("://", StringComparison.Ordinal)) return;
        if (RemotePath.Parse(RemotePath.FromWebAddress(_host.Text.Trim())) is not { } parsed) return;
        Fill(parsed.Address, parsed.ServerPath);
        _host.CaretIndex = _host.Text.Length;
        UpdateFields();
    }

    private void UpdateFields()
    {
        var sftp = Protocol == RemoteProtocol.Sftp;
        _keyPanel.Visibility = sftp ? Visibility.Visible : Visibility.Collapsed;
        _warning.Text = ServerFields.ProtocolNote(Protocol) ?? "";
        _warning.Visibility = _warning.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _passwordLabel.Text = sftp && _key.Text.Trim().Length > 0 ? T("Heslo ku kľúču:") : T("Heslo:");
        AutomationPropertiesHelper.SetName(_password, _passwordLabel.Text.TrimEnd(':'));
    }

    private void ShowError(string? text)
    {
        _error.Text = text ?? "";
        _error.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private RemoteAddress? ReadAddress()
    {
        var host = _host.Text.Trim();
        var user = _user.Text.Trim();
        if (host.Length == 0)
        {
            ShowError(T("Zadajte adresu servera."));
            return null;
        }
        if (!int.TryParse(_port.Text.Trim(), out var port) || port is < 1 or > 65535)
        {
            ShowError(T("Port musí byť číslo od 1 do 65535."));
            return null;
        }
        if (user.Length == 0 && Protocol == RemoteProtocol.Sftp)
        {
            ShowError(T("Zadajte meno používateľa."));
            return null;
        }
        // Cez cestu a späť: rovnaké overenie a zápis ako pri adrese napísanej do adresného riadka.
        if (RemotePath.Parse(new RemoteAddress(Protocol, host, port, user).Key) is { ServerPath: "/" } parsed && parsed.Address.User == user) return parsed.Address;
        ShowError(T("Neplatná adresa servera."));
        return null;
    }

    private async Task ConnectAsync()
    {
        if (_connecting is not null || ReadAddress() is not { } address) return;
        ShowError(null);
        var key = Protocol == RemoteProtocol.Sftp && _key.Text.Trim() is { Length: > 0 } file ? file.Trim('"') : null;
        var password = _password.Password;
        _fields.IsEnabled = _ok.IsEnabled = false;
        _ok.Content = T("Pripája sa…");
        using var connecting = _connecting = new CancellationTokenSource();
        try
        {
            var home = await RemoteServers.ConnectAsync(address, new RemoteCredentials(password, key), ShowError, connecting.Token);
            if (home is null || connecting.IsCancellationRequested) return;
            var folder = _folder.Text.Trim().Replace('\\', '/');
            if (folder.Length == 0) folder = home;
            else if (!folder.StartsWith('/')) folder = home.TrimEnd('/') + "/" + folder;

            if (_edited is not null || _save.IsChecked == true) Save(address, folder, key);
            if (_remember.IsChecked == true)
            {
                if (RemoteServers.SavePassword(address, password) is { } problem)
                    MessageBox.Show(this, F("Heslo sa nepodarilo uložiť: {0}", problem), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            else RemoteServers.ForgetPassword(address);
            ResultPath = RemotePath.From(address, folder);
            DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            ShowError(ex.Message);
        }
        finally
        {
            _connecting = null;
            _fields.IsEnabled = _ok.IsEnabled = true;
            _ok.Content = T("Pripojiť");
        }
    }

    private void Save(RemoteAddress address, string folder, string? key)
    {
        var servers = App.Settings.Servers;
        var server = _edited ?? servers.FirstOrDefault(s => s.Address == address.Key);
        if (server is null) servers.Add(server = new RemoteServer());
        if (_edited is not null && _edited.Address != address.Key && RemotePath.Parse(_edited.Address) is { } old) RemoteServers.ForgetPassword(old.Address);
        var known = server.Address.Length > 0 && _edited is null;   // znova pripojený uložený server: nevyplnené údaje ostanú
        server.Address = address.Key;
        if (!known || _folder.Text.Trim().Length > 0) server.Folder = folder;
        server.KeyFile = key;
        if (_name.Text.Trim() is { Length: > 0 } name) server.Name = name;
        else if (!known) server.Name = address.Host;
        App.Settings.Save();
    }
}

/// <summary>Heslo k serveru, keď nie je uložené alebo ho server odmietol.</summary>
internal static class LoginDialog
{
    public static RemoteCredentials? Ask(Window? owner, RemoteAddress address, string? error, string? keyFile)
    {
        var dialog = Create(owner, address, error, keyFile, out var read);
        return dialog.ShowDialog() == true ? read() : null;
    }

    internal static Window Create(Window? owner, RemoteAddress address, string? error, string? keyFile, out Func<RemoteCredentials> read)
    {
        var dialog = new Window();
        ServerFields.Setup(dialog, owner, T("Prihlásenie na server"), 420);
        var sftp = address.Protocol == RemoteProtocol.Sftp;
        var password = ServerFields.Secret();
        var key = ServerFields.CodeBox(keyFile ?? "");
        var label = ServerFields.Label("");
        void UpdateLabel()
        {
            label.Text = sftp && key.Text.Trim().Length > 0 ? T("Heslo ku kľúču:") : T("Heslo:");
            AutomationPropertiesHelper.SetName(password, label.Text.TrimEnd(':'));
        }
        key.TextChanged += (_, _) => UpdateLabel();
        UpdateLabel();
        var remember = ServerFields.Check(T("Zapamätať heslo (v Správcovi poverení Windowsu)"), false);
        var problem = ServerFields.Error();
        if (error is not null)
        {
            problem.Text = error;
            problem.Visibility = Visibility.Visible;
        }

        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = Ltr(address.Url), FontWeight = FontWeights.SemiBold, FontSize = 15, Margin = new Thickness(0, 0, 0, 10), TextTrimming = TextTrimming.CharacterEllipsis });
        panel.Children.Add(problem);
        panel.Children.Add(label);
        panel.Children.Add(password);
        if (sftp)
        {
            panel.Children.Add(ServerFields.Label(T("Súkromný kľúč SSH (nepovinné):"), key));
            panel.Children.Add(ServerFields.KeyRow(dialog, key));
        }
        if (address.IsUnencrypted) panel.Children.Add(ServerFields.Note(ServerFields.ProtocolNote(address.Protocol)!));
        panel.Children.Add(remember);
        var ok = new Button { Content = T("Pripojiť"), IsDefault = true, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0) };
        panel.Children.Add(ServerFields.Buttons(dialog, ok, new Button { Content = T("Zrušiť"), IsCancel = true, MinWidth = 80 }));
        dialog.Content = panel;
        ok.Click += (_, _) => dialog.DialogResult = true;
        dialog.Loaded += (_, _) => password.Focus();

        read = () =>
        {
            var file = sftp && key.Text.Trim() is { Length: > 0 } path ? path.Trim('"') : null;
            if (remember.IsChecked == true) RemoteServers.SavePassword(address, password.Password);
            if (RemoteServers.Find(address) is { } server && server.KeyFile != file)
            {
                server.KeyFile = file;
                App.Settings.Save();
            }
            return new RemoteCredentials(password.Password, file);
        };
        return dialog;
    }
}
