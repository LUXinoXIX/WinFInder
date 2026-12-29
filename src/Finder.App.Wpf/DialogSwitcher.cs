using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Finder.Core.History;
using Finder.Core.Integration;
using Finder.Shell;

namespace FinderApp;

/// <summary>
/// Prepínanie dialógov Otvoriť / Uložiť ako v iných aplikáciách (ako Listary, Directory Opus). Keď je v popredí
/// systémový dialóg súborov: Ctrl+G ho prepne do priečinka, ktorý je otvorený vo Finderi (aktívna karta naposledy
/// aktívneho okna), a pri dialógu je malé tlačidlo Findra s ponukou otvorených kariet, pripnutých a často používaných
/// priečinkov. Systémový dialóg sa nenahrádza; bez hookov do cudzích procesov (len udalosti okien mimo procesu,
/// WINEVENT_OUTOFCONTEXT) a Ctrl+G je zaregistrované len kým je dialóg v popredí.
/// </summary>
internal static class DialogSwitcher
{
    private const int HotkeyId = 0x4647;   // „FG"
    private const uint ModControl = 0x2, ModNoRepeat = 0x4000, VkG = 0x47;
    private const uint EventSystemForeground = 0x0003, WinEventOutOfContext = 0x0000, WinEventSkipOwnProcess = 0x0002;
    private const int WmHotkey = 0x0312;
    private const double ButtonWidth = 34, ButtonHeight = 26;

    private static WinEventProc? _foregroundProc;   // delegát musí žiť, kým beží hook
    private static IntPtr _foregroundHook;
    private static HwndSource? _messages;
    private static bool _hotkey;
    private static IntPtr _dialog;
    private static Window? _button;
    private static DispatcherTimer? _tracker;
    private static DispatcherTimer? _probe;          // dialog ešte nemá ovládacie prvky, keď príde do popredia
    private static IntPtr _candidate;
    private static int _probeTicks;
    private static IntPtr _keyboardHook;             // náhrada za Ctrl+G, ak ho má zaregistrované iný program
    private static LowLevelKeyboardProc? _keyboardProc;

    /// <summary>Stav pre diagnostiku a test v CI.</summary>
    public static string Status => $"hook={IsRunning} dialog={_dialog != IntPtr.Zero} hotkey={_hotkey} keyboardHook={_keyboardHook != IntPtr.Zero}";

    public static bool IsRunning => _foregroundHook != IntPtr.Zero;

    /// <summary>Zapne alebo vypne podľa nastavenia (volá sa pri štarte a po zmene v Nastaveniach).</summary>
    public static void Apply()
    {
        if (App.Settings.DialogSwitch && App.Options.ScreenshotPath is null) Start();
        else Stop();
    }

    public static void Start()
    {
        if (IsRunning) return;
        _messages ??= CreateMessageWindow();
        _foregroundProc = OnForegroundChanged;
        _foregroundHook = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, _foregroundProc, 0, 0,
            WinEventOutOfContext | WinEventSkipOwnProcess);
        var current = GetForegroundWindow();
        if (FileDialogs.IsFileDialog(current)) Attach(current);
    }

    public static void Stop()
    {
        if (_foregroundHook != IntPtr.Zero) UnhookWinEvent(_foregroundHook);
        _foregroundHook = IntPtr.Zero;
        Detach();
    }

    // ---------------------------------------------------------------- sledovanie dialógu

    private static void OnForegroundChanged(IntPtr hook, uint type, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd == _dialog) return;
        if (FileDialogs.IsFileDialog(hwnd)) Attach(hwnd);
        else if (!IsOwnWindow(hwnd))
        {
            Detach();
            // Dialóg príde do popredia skôr, ako má pole Názov súboru (najmä nový dialóg Windows 10/11): skúšať ešte 3 s.
            if (hwnd != IntPtr.Zero && FileDialogs.ClassName(hwnd) == "#32770") Probe(hwnd);
        }
    }

    private static void Probe(IntPtr hwnd)
    {
        _candidate = hwnd;
        _probeTicks = 0;
        _probe ??= new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (_, _) =>
        {
            if (_candidate == IntPtr.Zero || ++_probeTicks > 20 || GetForegroundWindow() != _candidate)
            {
                _candidate = IntPtr.Zero;
                _probe!.Stop();
                return;
            }
            if (!FileDialogs.IsFileDialog(_candidate)) return;
            var dialog = _candidate;
            _candidate = IntPtr.Zero;
            _probe!.Stop();
            Attach(dialog);
        }, Dispatcher.CurrentDispatcher);
        _probe.Stop();
        _probe.Start();
    }

    private static void Attach(IntPtr dialog)
    {
        _dialog = dialog;
        if (!_hotkey && _messages is not null)
            _hotkey = RegisterHotKey(_messages.Handle, HotkeyId, ModControl | ModNoRepeat, VkG);
        if (!_hotkey && _keyboardHook == IntPtr.Zero)
        {
            // Ctrl+G má zaregistrované iný program: zachytiť klávesy len kým je dialóg v popredí.
            _keyboardProc = OnKeyboard;
            _keyboardHook = SetWindowsHookEx(WhKeyboardLl, _keyboardProc, GetModuleHandle(null), 0);
        }
        ShowButton();
        _tracker ??= new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background, (_, _) => Track(), Dispatcher.CurrentDispatcher);
        _tracker.Start();
    }

    private static void Detach()
    {
        _dialog = IntPtr.Zero;
        if (_hotkey && _messages is not null) UnregisterHotKey(_messages.Handle, HotkeyId);
        _hotkey = false;
        if (_keyboardHook != IntPtr.Zero) UnhookWindowsHookEx(_keyboardHook);
        _keyboardHook = IntPtr.Zero;
        _tracker?.Stop();
        if (_button is not null)
        {
            _button.Hide();
            new WindowInteropHelper(_button).Owner = IntPtr.Zero;
        }
    }

    /// <summary>Tlačidlo ide s dialógom (presun, zmena veľkosti); dialóg zavretý → skryť.</summary>
    private static void Track()
    {
        if (_dialog == IntPtr.Zero) return;
        if (!FileDialogs.IsWindow(_dialog) || !FileDialogs.IsWindowVisible(_dialog) || IsIconic(_dialog))
        {
            Detach();
            return;
        }
        Place();
    }

    private static bool IsOwnWindow(IntPtr hwnd)
    {
        FileDialogs.GetWindowThreadProcessId(hwnd, out var pid);
        return pid == Environment.ProcessId;
    }

    // ---------------------------------------------------------------- Ctrl+G

    private static HwndSource CreateMessageWindow()
    {
        var source = new HwndSource(new HwndSourceParameters("FinderDialogSwitch") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        source.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg == WmHotkey && wParam == (IntPtr)HotkeyId)
            {
                handled = true;
                OnCtrlG();
            }
            return IntPtr.Zero;
        });
        return source;
    }

    /// <summary>Ctrl+G v dialógu: priečinok Findra; ak žiadny nie je (Finder má otvorené Tento počítač a pod.), ukáže ponuku.</summary>
    private static void OnCtrlG()
    {
        if (_dialog == IntPtr.Zero) return;
        if (CurrentFolder() is { } folder) _ = SwitchAsync(_dialog, folder);
        else if ((_button?.Content as Border)?.Child is FrameworkElement anchor) _ = ShowMenuAsync(anchor);
    }

    private static IntPtr OnKeyboard(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && (wParam == (IntPtr)0x0100 || wParam == (IntPtr)0x0104) && Marshal.ReadInt32(lParam) == VkG
            && GetAsyncKeyState(0x11) < 0 && GetAsyncKeyState(0x12) >= 0 && GetAsyncKeyState(0x10) >= 0
            && _dialog != IntPtr.Zero && GetForegroundWindow() == _dialog)
        {
            Dispatcher.CurrentDispatcher.BeginInvoke(OnCtrlG);
            return (IntPtr)1;   // kláves nejde do dialógu
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    /// <summary>Priečinok aktívnej karty naposledy aktívneho okna Findra (len ak sa dá napísať do dialógu).</summary>
    public static string? CurrentFolder()
    {
        var path = MainWindow.LastActive?.CurrentFolderForDialogs;
        return path is not null && DialogTargets.IsTypeable(path) ? path : null;
    }

    public static async Task SwitchAsync(IntPtr dialog, string folder)
    {
        if (!await FileDialogs.NavigateAsync(dialog, folder)) return;
        SetForegroundWindow(dialog);
    }

    // ---------------------------------------------------------------- tlačidlo pri dialógu

    private static void ShowButton()
    {
        _button ??= CreateButton();
        var helper = new WindowInteropHelper(_button);
        helper.EnsureHandle();
        helper.Owner = _dialog;   // ostane nad dialógom a zmizne s ním (vlastník z iného procesu, bez hookov)
        _button.Show();
        Place();
    }

    private static Window CreateButton()
    {
        var button = new Button
        {
            Width = 30,
            Height = 24,
            Padding = new Thickness(0),
            ToolTip = T("Priečinky z Findra (Ctrl+G = aktuálny priečinok)"),
            Content = new Image
            {
                Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/AppIcon.png")),
                Width = 16,
                Height = 16,
            },
        };
        if (Application.Current.TryFindResource("FlatButton") is Style style) button.Style = style;
        button.Click += async (_, _) => await ShowMenuAsync(button);
        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Width = ButtonWidth,
            Height = ButtonHeight,
            Content = new Border
            {
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(1),
                Child = button,
            },
            Title = "Finder",
        };
        if (window.Content is Border border)
        {
            border.SetResourceReference(Border.BackgroundProperty, "FinderMenuBrush");
            border.SetResourceReference(Border.BorderBrushProperty, "FinderBorderBrush");
        }
        window.SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x08000000 | 0x80);   // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            // WS_POPUP: bežné okno má od Windowsu najmenšiu šírku (~136 px), tlačidlo má byť malé.
            SetWindowLong(hwnd, -16, unchecked((int)0x80000000) | (GetWindowLong(hwnd, -16) & 0x10000000));
        };
        if (Finder.Core.Localization.Loc.IsRightToLeft) window.FlowDirection = FlowDirection.RightToLeft;
        return window;
    }

    /// <summary>V titulnom pruhu dialógu vľavo od tlačidla Zavrieť (ako Listary).</summary>
    private static void Place()
    {
        if (_button is null || _dialog == IntPtr.Zero || !GetWindowRect(_dialog, out var rect)) return;
        var hwnd = new WindowInteropHelper(_button).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var own)) return;
        var dpi = GetDpiForWindow(_dialog) / 96.0;
        var width = (int)Math.Round(ButtonWidth * dpi);
        var height = (int)Math.Round(ButtonHeight * dpi);
        var x = rect.Right - width - (int)(56 * dpi);
        var y = rect.Top + (int)(4 * dpi);
        if (own.Left != x || own.Top != y || own.Right - own.Left != width || own.Bottom - own.Top != height)
            SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, 0x0004 | 0x0010);   // NOZORDER | NOACTIVATE
    }

    /// <summary>Ponuka: aktuálny priečinok Findra, otvorené karty, pripnuté, často používané.</summary>
    internal static async Task<ContextMenu> BuildMenuAsync(IntPtr dialog)
    {
        var (current, tabs) = MainWindow.FoldersForDialogs();
        var pinned = (App.Settings.Favorites ?? MainWindow.DefaultFavorites()).ToList();
        var useHistory = App.Settings.RecordHistory;
        var targets = await Task.Run(() =>
        {
            var frequent = useHistory ? FrequentFolders.Rank(MainWindow.History.ReadAll(), pinned, 12, DateTimeOffset.Now) : new List<string>();
            return DialogTargets.Build(current, tabs, pinned, frequent, MainWindow.FolderExists);
        });

        var menu = new ContextMenu();
        DialogTargetGroup? group = null;
        foreach (var target in targets)
        {
            if (target.Group != group)
            {
                if (group is not null) menu.Items.Add(new Separator());
                group = target.Group;
                menu.Items.Add(new MenuItem { Header = GroupTitle(target.Group), IsEnabled = false });
            }
            var (glyph, title) = MainWindow.FavoriteLook(target.Path);
            var item = new MenuItem
            {
                Header = title,
                InputGestureText = target.Group == DialogTargetGroup.Current ? "Ctrl+G" : "",
                ToolTip = target.Path,
                Icon = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14 },
            };
            var path = target.Path;
            item.Click += async (_, _) => await SwitchAsync(dialog, path);
            menu.Items.Add(item);
        }
        if (targets.Count == 0) menu.Items.Add(new MenuItem { Header = T("Vo Finderi nie je otvorený žiadny priečinok"), IsEnabled = false });
        return menu;
    }

    private static string GroupTitle(DialogTargetGroup group) => group switch
    {
        DialogTargetGroup.Current => T("Aktuálne vo Finderi"),
        DialogTargetGroup.Tabs => T("Otvorené karty"),
        DialogTargetGroup.Pinned => T("Pripnuté"),
        _ => T("Často používané"),
    };

    private static async Task ShowMenuAsync(FrameworkElement anchor)
    {
        if (_dialog == IntPtr.Zero) return;
        var menu = await BuildMenuAsync(_dialog);
        menu.PlacementTarget = anchor;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    // ---------------------------------------------------------------- test v CI (--dialog-test)

    /// <summary>
    /// Nájde dialóg súborov iného procesu (otvorí ho skript screenshotov), ukáže tlačidlo a ponuku, zachytí obrazovku,
    /// prepne dialóg do priečinka Findra (ako Ctrl+G) a zachytí znova. Výsledok: &lt;png&gt;-menu.png a &lt;png&gt;.
    /// </summary>
    public static async Task RunTestAsync(string screenshot)
    {
        var log = new List<string>();
        try
        {
            var dialog = IntPtr.Zero;
            for (var i = 0; i < 60 && dialog == IntPtr.Zero; i++)
            {
                dialog = FileDialogs.FindAny((uint)Environment.ProcessId);
                if (dialog == IntPtr.Zero) await Task.Delay(500);
            }
            log.Add($"dialog={(dialog != IntPtr.Zero)}");
            if (dialog == IntPtr.Zero) return;
            Start();   // skutočná cesta: udalosť popredia → rozpoznanie dialógu → Ctrl+G
            SetForegroundWindow(dialog);
            await Task.Delay(1500);
            log.Add("after-foreground: " + Status);
            if (_dialog != dialog) Attach(dialog);
            await Task.Delay(800);
            log.Add($"edit-before={FileDialogs.GetText(FileDialogs.FindFileNameEdit(dialog))}");
            var menu = await BuildMenuAsync(dialog);
            menu.PlacementTarget = (_button?.Content as Border)?.Child as UIElement;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
            await Task.Delay(1000);
            ScreenCapture.SaveAround(dialog, Path.ChangeExtension(screenshot, null) + "-menu.png");
            menu.IsOpen = false;
            var folder = CurrentFolder();
            log.Add($"folder={folder}");
            SetForegroundWindow(dialog);
            await Task.Delay(300);
            SendCtrlG();
            log.Add("ctrl+g sent: " + Status);
            await Task.Delay(2000);
            log.Add($"edit-after={FileDialogs.GetText(FileDialogs.FindFileNameEdit(dialog))}");
            ScreenCapture.SaveAround(dialog, screenshot);
            FileDialogs.Close(dialog);
        }
        finally
        {
            foreach (var line in log) Console.Error.WriteLine("dialog: " + line);
            try { File.WriteAllLines(Path.ChangeExtension(screenshot, ".dialog.txt"), log); } catch (IOException) { }
            Detach();
            Application.Current.Shutdown();
        }
    }

    private static void SendCtrlG()
    {
        keybd_event(0x11, 0, 0, UIntPtr.Zero);
        keybd_event((byte)VkG, 0, 0, UIntPtr.Zero);
        keybd_event((byte)VkG, 0, 2, UIntPtr.Zero);
        keybd_event(0x11, 0, 2, UIntPtr.Zero);
    }

    // ---------------------------------------------------------------- Win32

    private const int WhKeyboardLl = 13;
    private delegate IntPtr LowLevelKeyboardProc(int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int id, LowLevelKeyboardProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);

    private delegate void WinEventProc(IntPtr hook, uint type, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    internal static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
}

/// <summary>Snímka časti obrazovky okolo okna (test prepínania dialógov v CI; RenderTargetBitmap cudzie okno nevidí).</summary>
internal static class ScreenCapture
{
    public static void SaveAround(IntPtr hwnd, string path, int margin = 24)
    {
        if (!DialogSwitcher.GetWindowRect(hwnd, out var r)) return;
        int x = Math.Max(0, r.Left - margin), y = Math.Max(0, r.Top - margin);
        int width = r.Right - r.Left + 2 * margin, height = r.Bottom - r.Top + 2 * margin + 260;   // + miesto pre ponuku
        var screen = GetDC(IntPtr.Zero);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        var old = SelectObject(memory, bitmap);
        try
        {
            BitBlt(memory, 0, 0, width, height, screen, x, y, 0x00CC0020 | 0x40000000);   // SRCCOPY | CAPTUREBLT
            SelectObject(memory, old);
            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty,
                System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source));
            using var file = File.Create(path);
            encoder.Save(file);
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
}
