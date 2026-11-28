using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace FinderApp;

/// <summary>
/// Jedna inštancia Findra (ako Prieskumník): ďalšie spustenie (dvojklik na priečinok, Win+E, „Zobraziť v priečinku")
/// pošle argumenty bežiacemu Finderu, ten otvorí novú kartu a príde do popredia. Pomenovaná rúra len pre tohto používateľa.
/// </summary>
internal static class SingleInstance
{
    private static readonly string Name = $"FinderForWindows-{Environment.UserName}-{System.Diagnostics.Process.GetCurrentProcess().SessionId}";
    private static Mutex? _mutex;

    /// <summary>Prvá inštancia vráti true. Ďalšia pošle argumenty prvej a vráti false (má skončiť).</summary>
    public static bool TryBecomePrimary(string[] args)
    {
        _mutex = new Mutex(initiallyOwned: true, @"Local\" + Name, out var created);
        if (created) return true;
        try
        {
            AllowSetForegroundWindow(-1);   // ASFW_ANY: bežiaci Finder smie prísť do popredia
            using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.Out);
            pipe.Connect(3000);
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(args));
            pipe.Write(bytes);
            return false;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return true;   // prvá inštancia neodpovedá (visí, končí): radšej otvoriť nové okno
        }
    }

    /// <summary>Počúva na ďalšie spustenia; <paramref name="received"/> sa volá na pozadí.</summary>
    public static void Listen(Action<string[]> received)
    {
        var thread = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte);
                    pipe.WaitForConnection();
                    using var reader = new StreamReader(pipe, Encoding.UTF8);
                    var args = JsonSerializer.Deserialize<string[]>(reader.ReadToEnd()) ?? Array.Empty<string>();
                    received(args);
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                {
                    Thread.Sleep(200);
                }
            }
        })
        {
            IsBackground = true,
            Name = "Finder single instance",
        };
        thread.Start();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
