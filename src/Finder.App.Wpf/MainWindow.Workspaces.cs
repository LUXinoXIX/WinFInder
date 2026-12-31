using System.IO;
using System.Windows;
using System.Windows.Controls;
using Finder.Core.Tabs;

namespace FinderApp;

/// <summary>
/// Plochy (druhý riadok lišty): uložené skupiny kariet. Klik na plochu vymení karty tohto okna; pôvodné karty sa dajú vrátiť
/// cez Ctrl+Shift+T (ako zavreté okno). Uloženie s rovnakým názvom plochu nahradí.
/// </summary>
public partial class MainWindow
{
    /// <summary>Plocha naposledy otvorená alebo uložená v tomto okne (fajka v ponuke, navrhnutý názov pri uložení).</summary>
    private string? _workspace;

    private List<Control> WorkspaceItems()
    {
        var entries = new List<Control>();
        var all = App.Settings.Workspaces;
        foreach (var workspace in all)
        {
            var item = Item(Escape(workspace.Name), Plural(workspace.Window.Tabs.Count, "{0} karta", "{0} karty", "{0} kariet"), () => _ = OpenWorkspaceAsync(workspace, newWindow: false));
            item.IsChecked = _workspace is not null && Workspaces.Same(workspace.Name, _workspace);
            item.ToolTip = string.Join(Environment.NewLine, workspace.Window.Tabs.Select(t => t.Second is null ? t.Path : $"{t.Path}  |  {t.Second}"));
            entries.Add(item);
        }
        if (all.Count > 0) entries.Add(new Separator());
        entries.Add(Item(T("Uložiť karty ako plochu…"), null, SaveWorkspace, "\uE74E"));
        if (all.Count > 0)
        {
            entries.Add(Submenu(T("Otvoriť v novom okne"), w => _ = OpenWorkspaceAsync(w, newWindow: true)));
            entries.Add(Submenu(T("Premenovať"), RenameWorkspace));
            entries.Add(Submenu(T("Odstrániť plochu"), RemoveWorkspace));
        }
        return entries;

        MenuItem Submenu(string header, Action<Workspace> action)
        {
            var item = Item(header, null, null);
            foreach (var workspace in all) item.Items.Add(Item(Escape(workspace.Name), null, () => action(workspace)));
            return item;
        }

        // „_" v názve by ponuka brala ako skratku
        static string Escape(string text) => text.Replace("_", "__");
    }

    private void StoreWorkspaces(List<Workspace> all)
    {
        App.Settings.Workspaces = all;
        App.Settings.Save();
    }

    private void SaveWorkspace()
    {
        var suggested = _workspace ?? Path.GetFileName(_nav.CurrentPath?.TrimEnd('\\')) ?? "";
        if (RenameDialog.Ask(this, suggested, isDirectory: true, T("Uložiť karty ako plochu"), T("Názov plochy:"), T("Uložiť"), validateName: false) is not { } name) return;
        var session = CaptureSession();
        if (session.Tabs.Count == 0) return;
        var known = Workspaces.Find(App.Settings.Workspaces, name);
        if (known is not null && (_workspace is null || !Workspaces.Same(name, _workspace))
            && MessageBox.Show(this, F("Plocha „{0}“ už existuje. Nahradiť ju kartami tohto okna?", known.Name), AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        StoreWorkspaces(Workspaces.Save(App.Settings.Workspaces, name, session));
        _workspace = name;
    }

    private void RenameWorkspace(Workspace workspace)
    {
        if (RenameDialog.Ask(this, workspace.Name, isDirectory: true, label: T("Názov plochy:"), validateName: false) is not { } name) return;
        if (Workspaces.Rename(App.Settings.Workspaces, workspace.Name, name) is not { } renamed)
        {
            ShowError(F("Plocha „{0}“ už existuje.", name));
            return;
        }
        if (_workspace is not null && Workspaces.Same(_workspace, workspace.Name)) _workspace = name;
        StoreWorkspaces(renamed);
    }

    private void RemoveWorkspace(Workspace workspace)
    {
        if (MessageBox.Show(this, F("Odstrániť plochu „{0}“? Priečinkov ani súborov sa to netýka.", workspace.Name), AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        StoreWorkspaces(Workspaces.Remove(App.Settings.Workspaces, workspace.Name));
        if (_workspace is not null && Workspaces.Same(_workspace, workspace.Name)) _workspace = null;
    }

    private bool _openingWorkspace;

    internal async Task OpenWorkspaceAsync(Workspace workspace, bool newWindow)
    {
        if (_openingWorkspace) return;
        _openingWorkspace = true;
        try
        {
            if (await ExistingSessionAsync(new() { workspace.Window }, servers: true) is not [var window, ..])
            {
                ShowError(F("Priečinky plochy „{0}“ už neexistujú alebo nie sú dostupné.", workspace.Name));
                return;
            }
            if (newWindow)
            {
                OpenRestoredWindow(window, this)._workspace = workspace.Name;
                return;
            }
            var before = CaptureSession();
            var old = _tabs.Tabs.ToList();
            _tabs.Activate(_tabs.Count - 1);   // nové karty prídu na koniec v uloženom poradí
            foreach (var tab in window.Tabs)
            {
                OpenTabSession(tab);
                await Task.Delay(50);
            }
            foreach (var tab in old)
                if (_tabs.IndexOf(tab) is >= 0 and var index) CloseTab(index, remember: false);
            _closedTabs.AddWindow(before);
            SelectTab(window.Active);
            _workspace = workspace.Name;
        }
        finally
        {
            _openingWorkspace = false;
        }
    }

    /// <summary>Test v CI: karty okna, aktívna s „*".</summary>
    internal string DescribeTabsForKeyTest() => "tabs=[" + string.Join(", ", _tabs.Tabs.Select((t, i) => (i == _tabs.ActiveIndex ? "*" : "") + Path.GetFileName(t.Nav.CurrentPath))) + "]";
}
