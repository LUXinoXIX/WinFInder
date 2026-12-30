using System.ComponentModel;
using System.IO;
using System.Windows;
using Finder.Core.Remote;
using Finder.Remote;
using Finder.Shell;

namespace FinderApp;

/// <summary>Uložený server v ľavom paneli. Heslo tu nie je (je v Správcovi poverení, pozri <see cref="CredentialStore"/>).</summary>
public sealed class RemoteServer
{
    public string Name { get; set; } = "";
    /// <summary>Koreň servera v tvare <c>sftp:\meno@server</c> (<see cref="RemoteAddress.Key"/>).</summary>
    public string Address { get; set; } = "";
    /// <summary>Priečinok na serveri, ktorý sa otvorí (<c>/var/www</c>).</summary>
    public string Folder { get; set; } = "/";
    /// <summary>Súkromný kľúč SSH namiesto hesla (len SFTP).</summary>
    public string? KeyFile { get; set; }

    internal string? Path => RemotePath.Parse(Address) is { } p ? RemotePath.From(p.Address, Folder) : null;
}

/// <summary>Pripojenia na servery SFTP / FTPS / FTP spoločné pre všetky okná a otázky na heslo a totožnosť servera.</summary>
internal static class RemoteServers
{
    public static readonly RemoteConnections Connections = new(RemoteClients.ConnectAsync, new Prompts());

    /// <summary>
    /// Okno pripojenia si odmietnuté heslo ukáže samo: kým je nastavené, na heslo sa nepýta ďalšie okno. Platí len pre
    /// pripojenie spustené z toho okna.
    /// </summary>
    private static readonly AsyncLocal<Action<string>?> LoginFailed = new();

    /// <summary>Automatické screenshoty: heslo z premennej prostredia a bez otázok (skúšobný server v CI).</summary>
    private static string? TestPassword =>
        App.Options.ScreenshotPath is null ? null : Environment.GetEnvironmentVariable("FINDER_REMOTE_PASSWORD");

    public static RemoteServer? Find(RemoteAddress address) => App.Settings.Servers.FirstOrDefault(s => s.Address == address.Key);

    /// <summary>
    /// Pripojí sa s danými údajmi (staré pripojenia zavrie) a vráti domovský priečinok na serveri.
    /// Null = používateľ to zrušil alebo server odmietol prihlásenie (vtedy <paramref name="loginFailed"/>).
    /// </summary>
    public static async Task<string?> ConnectAsync(RemoteAddress address, RemoteCredentials credentials, Action<string> loginFailed, CancellationToken token)
    {
        await Connections.DisconnectAsync(address);
        Connections.SetCredentials(address, credentials);
        LoginFailed.Value = loginFailed;
        try
        {
            return await Connections.HomeDirectoryAsync(address, token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            LoginFailed.Value = null;
        }
    }

    /// <summary>Heslo do Správcu poverení. Vráti text chyby, alebo null.</summary>
    public static string? SavePassword(RemoteAddress address, string password)
    {
        try
        {
            CredentialStore.Write(address.Key, address.User, password);
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or ArgumentException)
        {
            App.LogError(ex);
            return ex.Message;
        }
    }

    public static void ForgetPassword(RemoteAddress address)
    {
        try
        {
            CredentialStore.Delete(address.Key);
        }
        catch (Win32Exception ex)
        {
            App.LogError(ex);
        }
    }

    /// <summary>Okno, nad ktorým sa ukáže otázka.</summary>
    private static Window? ActiveWindow =>
        Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
        ?? (Window?)MainWindow.LastActive;

    private sealed class Prompts : IRemotePrompts
    {
        private static Task<T> OnUi<T>(Func<T> ask) => Application.Current.Dispatcher.InvokeAsync(ask).Task;

        public async Task<RemoteCredentials?> GetCredentialsAsync(RemoteAddress address, string? error)
        {
            if (LoginFailed.Value is { } failed)
            {
                if (error is not null) await OnUi(() => { failed(error); return true; }).ConfigureAwait(false);
                return null;
            }
            if (TestPassword is { } test) return error is null ? new RemoteCredentials(test) : null;
            if (App.Options.ScreenshotPath is not null) return null;   // v CI nesmie zostať visieť okno
            if (error is null)
            {
                if (address.User.Length == 0 && address.Protocol != RemoteProtocol.Sftp) return new RemoteCredentials("");   // anonymné FTP
                var saved = await OnUi(() => Find(address)).ConfigureAwait(false);
                var password = CredentialStore.Read(address.Key);
                if (password is not null || saved?.KeyFile is not null) return new RemoteCredentials(password ?? "", saved?.KeyFile);
            }
            return await OnUi(() => LoginDialog.Ask(ActiveWindow, address, error, Find(address)?.KeyFile)).ConfigureAwait(false);
        }

        public string? TrustedFingerprint(RemoteAddress address)
        {
            lock (App.Settings.ServerFingerprints) return App.Settings.ServerFingerprints.GetValueOrDefault(Id(address));
        }

        public Task<bool> ConfirmIdentityAsync(RemoteAddress address, string fingerprint, string? previous)
        {
            if (App.Options.ScreenshotPath is not null) return Task.FromResult(TestPassword is not null);
            return OnUi(() =>
            {
                var server = Ltr(address.Host + ":" + address.Port);
                var text = previous is null
                    ? F("Na server {0} sa pripájate prvýkrát. Jeho odtlačok je:\n\n{1}\n\nAk máte odtlačok od správcu servera, porovnajte ho. Dôverovať tomuto serveru a pripojiť sa?", server, fingerprint)
                    : F("Totožnosť servera {0} sa od posledného pripojenia zmenila.\n\nPredtým: {1}\nTeraz: {2}\n\nServer mohol byť preinštalovaný, ale môže ísť aj o podvrhnutý server, ktorý chce získať vaše heslo. Ak o zmene neviete, nepripájajte sa a overte si to u správcu.\n\nPripojiť sa aj tak?", server, previous, fingerprint);
                var icon = previous is null ? MessageBoxImage.Question : MessageBoxImage.Warning;
                var preferred = previous is null ? MessageBoxResult.Yes : MessageBoxResult.No;
                var title = previous is null ? T("Nový server") : T("Totožnosť servera sa zmenila");
                var answer = ActiveWindow is { } owner
                    ? MessageBox.Show(owner, text, title, MessageBoxButton.YesNo, icon, preferred)
                    : MessageBox.Show(text, title, MessageBoxButton.YesNo, icon, preferred);
                if (answer != MessageBoxResult.Yes) return false;
                lock (App.Settings.ServerFingerprints) App.Settings.ServerFingerprints[Id(address)] = fingerprint;
                App.Settings.Save();
                return true;
            });
        }

        /// <summary>Totožnosť patrí serveru a portu, nie používateľovi.</summary>
        private static string Id(RemoteAddress address) => (address with { User = "" }).Url;
    }
}
