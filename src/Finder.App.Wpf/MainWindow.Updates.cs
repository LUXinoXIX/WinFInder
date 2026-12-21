using System.Windows;

namespace FinderApp;

/// <summary>Tlačidlo „Aktualizovať" v hornej lište: zobrazí sa, keď je nová verzia stiahnutá (alebo dostupná pre prenosný .exe).</summary>
public partial class MainWindow
{
    private void InitUpdates()
    {
        void Refresh() => Dispatcher.BeginInvoke(RefreshUpdateButton);
        Updater.Changed += Refresh;
        Closed += (_, _) => Updater.Changed -= Refresh;
        RefreshUpdateButton();
    }

    private void RefreshUpdateButton()
    {
        var state = Updater.State;
        UpdateButton.Visibility = state is Updater.Status.Ready or Updater.Status.Available ? Visibility.Visible : Visibility.Collapsed;
        UpdateButtonText.Text = state == Updater.Status.Available ? T("Stiahnuť aktualizáciu") : T("Aktualizovať");
        UpdateButton.ToolTip = state == Updater.Status.Available
            ? F("Je k dispozícii verzia {0}. Otvorí stránku na stiahnutie.", Updater.NewVersion)
            : F("Nová verzia {0} je pripravená. Finder sa zavrie, nainštaluje ju a znova sa otvorí aj s oknami a kartami.", Updater.NewVersion);
    }

    private void OnUpdateClick(object sender, RoutedEventArgs e) => Updater.Install();
}
