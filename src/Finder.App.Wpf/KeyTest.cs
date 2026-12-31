using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FinderApp;

/// <summary>
/// Test skratiek v CI (--send-keys): pošle skutočné stlačenia klávesov cez SendInput, takže prejdú celou cestou
/// Windows → WPF ako od používateľa, a zapíše, koľko je okien a kariet. Výsledok: &lt;screenshot&gt;.keys.txt.
/// </summary>
internal static class KeyTest
{
    public static async Task RunAsync(MainWindow window, string keys, string screenshot)
    {
        var log = new List<string>();
        await Task.Delay(1500);
        window.Activate();
        SetForegroundWindow(new WindowInteropHelper(window).Handle);
        await Task.Delay(500);
        log.Add($"start: windows={Windows()} {window.DescribeForKeyTest()}");
        foreach (var chord in keys.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            // „type:dov" = písanie názvu (písmená rýchlo za sebou, ako používateľ pri skoku písaním)
            if (chord.StartsWith("type:", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var letter in chord[5..].Replace('_', ' '))
                {
                    Send(letter == ' ' ? "space" : letter.ToString());
                    await Task.Delay(150);
                }
                await Task.Delay(1200);
                log.Add($"{chord}: {window.DescribeForKeyTest()}");
                continue;
            }
            // „row:názov" = skutočný klik myšou na riadok (aj v druhom paneli), „pane:copy" / „pane:move" = tlačidlá medzi panelmi
            if (chord.StartsWith("row:", StringComparison.OrdinalIgnoreCase))
            {
                var point = window.RowCenterForKeyTest(chord[4..].Replace('_', ' '));
                if (point is { } p) Click(p);
                await Task.Delay(1200);
                log.Add($"{chord}{(point is null ? " (riadok sa nenašiel)" : "")}: {window.DescribeForKeyTest()}");
                continue;
            }
            // „view:list" = tlačidlo zobrazenia v lište (platí pre aktívny panel)
            if (chord.StartsWith("view:", StringComparison.OrdinalIgnoreCase))
            {
                window.ClickViewForKeyTest(chord[5..]);
                await Task.Delay(800);
                log.Add($"{chord}: {window.DescribeForKeyTest()}");
                continue;
            }
            if (chord.StartsWith("pane:", StringComparison.OrdinalIgnoreCase))
            {
                await window.TransferToOtherPaneAsync(move: chord.EndsWith("move", StringComparison.OrdinalIgnoreCase));
                await Task.Delay(1200);
                log.Add($"{chord}: {window.DescribeForKeyTest()}");
                continue;
            }
            // „tool:Archive" = tlačidlo druhého riadka lišty (názov v jazyku programu) a čo ponúka
            if (chord.StartsWith("tool:", StringComparison.OrdinalIgnoreCase))
            {
                log.Add($"{chord}: {window.ClickToolForKeyTest(chord[5..])} {window.DescribeForKeyTest()}");
                await Task.Delay(800);
                continue;
            }
            // „workspace:Účty" = otvoriť uloženú plochu v tomto okne
            if (chord.StartsWith("workspace:", StringComparison.OrdinalIgnoreCase))
            {
                if (Finder.Core.Tabs.Workspaces.Find(App.Settings.Workspaces, chord[10..].Replace('_', ' ')) is { } workspace) await window.OpenWorkspaceAsync(workspace, newWindow: false);
                await Task.Delay(800);
                log.Add($"{chord}: {window.DescribeTabsForKeyTest()}");
                continue;
            }
            // „click:ShelfMoveButton" = klik na pomenované tlačidlo okna
            if (chord.StartsWith("click:", StringComparison.OrdinalIgnoreCase))
            {
                if (window.FindName(chord[6..]) is System.Windows.Controls.Button button)
                    button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                await Task.Delay(2500);
                log.Add($"{chord}: {window.DescribeForKeyTest()}");
                continue;
            }
            if (!Send(chord)) { log.Add($"{chord}: neznámy kláves"); continue; }
            await Task.Delay(1200);
            log.Add($"{chord}: windows={Windows()} {window.DescribeForKeyTest()}");
        }
        // Nové okná (Ctrl+N) zavrieť, aby screenshot a koniec procesu ostali ako predtým.
        foreach (var other in Application.Current.Windows.OfType<MainWindow>().Where(w => w != window).ToList()) other.Close();
        window.Activate();
        try
        {
            File.WriteAllLines(Path.ChangeExtension(screenshot, ".keys.txt"), log);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        foreach (var line in log) Console.Error.WriteLine("keys: " + line);
    }

    private static int Windows() => Application.Current.Windows.OfType<MainWindow>().Count();

    /// <summary>„ctrl+shift+N" → stlačí modifikátory, kláves, pustí v opačnom poradí.</summary>
    private static bool Send(string chord)
    {
        var parts = chord.Split('+');
        var codes = new List<ushort>();
        foreach (var part in parts)
        {
            ushort? vk = part.ToLowerInvariant() switch
            {
                "ctrl" => 0x11,
                "shift" => 0x10,
                "alt" => 0x12,
                "tab" => 0x09,
                "esc" => 0x1B,
                "enter" => 0x0D,
                "space" => 0x20,
                var s when s.Length == 1 && char.IsLetterOrDigit(s[0]) => char.ToUpperInvariant(s[0]),
                _ => null,
            };
            if (vk is null) return false;
            codes.Add(vk.Value);
        }
        var inputs = new List<Input>();
        foreach (var code in codes) inputs.Add(Key(code, up: false));
        for (var i = codes.Count - 1; i >= 0; i--) inputs.Add(Key(codes[i], up: true));
        var array = inputs.ToArray();
        return SendInput((uint)array.Length, array, Marshal.SizeOf<Input>()) == array.Length;
    }

    private static Input Key(ushort vk, bool up) => new()
    {
        Type = 1,
        Keyboard = new KeyboardInput { Vk = vk, Flags = up ? 0x2u : 0u },
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Vk;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public KeyboardInput Keyboard;
        [FieldOffset(8)] private MouseInputPadding _padding;   // union má veľkosť MOUSEINPUT
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInputPadding
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    private static void Click(Point screen)
    {
        SetCursorPos((int)screen.X, (int)screen.Y);
        mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);   // MOUSEEVENTF_LEFTDOWN
        mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);   // MOUSEEVENTF_LEFTUP
    }

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, IntPtr extraInfo);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}
