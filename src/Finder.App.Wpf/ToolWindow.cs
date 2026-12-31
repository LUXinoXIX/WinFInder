using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace FinderApp;

/// <summary>Okno nástroja z druhého riadka lišty (Miesto, Duplikáty, Porovnať): Esc a Ctrl+W zatvoria, práca na pozadí sa dá zrušiť.</summary>
public class ToolWindow : Window
{
    /// <summary>Prvé načítanie (screenshoty naň čakajú).</summary>
    internal Task Loading { get; private protected set; } = Task.CompletedTask;

    private protected CancellationTokenSource? Running;

    public ToolWindow()
    {
        if (Loc.IsRightToLeft) FlowDirection = FlowDirection.RightToLeft;
        // Ako Quick Look: softvérové vykresľovanie, aby sa okno v Parallels nevykreslilo čierne.
        SourceInitialized += (_, _) =>
        {
            if (PresentationSource.FromVisual(this) is HwndSource source) source.CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape && (e.Key != Key.W || Keyboard.Modifiers != ModifierKeys.Control)) return;
            e.Handled = true;
            Close();
        };
        Closed += (_, _) => Running?.Cancel();
    }

    private protected static string FolderName(string path) => Path.GetFileName(Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path;

    private protected static string FileCount(int count) => Plural(count, "{0} súbor", "{0} súbory", "{0} súborov");
}

/// <summary>Riadok so zaškrtávacím políčkom.</summary>
public abstract class CheckRow : INotifyPropertyChanged
{
    private bool _isChecked;
    private bool _canCheck = true;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Volá sa po kliknutí používateľa aj po zmene z kódu.</summary>
    internal Action<CheckRow>? CheckedChanged { get; init; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value || (value && !CanCheck)) return;
            _isChecked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            CheckedChanged?.Invoke(this);
        }
    }

    public bool CanCheck
    {
        get => _canCheck;
        internal set
        {
            if (_canCheck == value) return;
            _canCheck = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanCheck)));
        }
    }
}
