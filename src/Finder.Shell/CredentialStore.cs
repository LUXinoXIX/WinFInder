using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Finder.Shell;

/// <summary>
/// Heslá k serverom v Správcovi poverení Windowsu (Ovládací panel → Správca poverení → Všeobecné poverenia).
/// Windows ich šifruje pre prihláseného používateľa; do nastavení Findra sa heslo nikdy nezapisuje.
/// </summary>
public static class CredentialStore
{
    private const string Prefix = "FinderForWindows:";
    private const int TypeGeneric = 1, PersistLocalMachine = 2, ErrorNotFound = 1168, MaxBlob = 2560;

    /// <summary>Null = nie je uložené.</summary>
    public static string? Read(string key)
    {
        if (!CredRead(Prefix + key, TypeGeneric, 0, out var pointer)) return null;
        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            return credential.CredentialBlob == IntPtr.Zero ? "" : Marshal.PtrToStringUni(credential.CredentialBlob, credential.CredentialBlobSize / 2);
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public static void Write(string key, string user, string password)
    {
        var bytes = Encoding.Unicode.GetBytes(password);
        if (bytes.Length > MaxBlob) throw new ArgumentException(T("Heslo je príliš dlhé na uloženie."), nameof(password));
        var blob = Marshal.AllocHGlobal(Math.Max(1, bytes.Length));
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var credential = new Credential
            {
                Type = TypeGeneric,
                TargetName = Prefix + key,
                CredentialBlob = blob,
                CredentialBlobSize = bytes.Length,
                Persist = PersistLocalMachine,
                UserName = user,
            };
            if (!CredWrite(ref credential, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            for (var i = 0; i < bytes.Length; i++) Marshal.WriteByte(blob, i, 0);
            Marshal.FreeHGlobal(blob);
            Array.Clear(bytes);
        }
    }

    public static void Delete(string key)
    {
        if (!CredDelete(Prefix + key, TypeGeneric, 0) && Marshal.GetLastWin32Error() is var error and not ErrorNotFound) throw new Win32Exception(error);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public int Flags;
        public int Type;
        [MarshalAs(UnmanagedType.LPWStr)] public string TargetName;
        [MarshalAs(UnmanagedType.LPWStr)] public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        [MarshalAs(UnmanagedType.LPWStr)] public string? TargetAlias;
        [MarshalAs(UnmanagedType.LPWStr)] public string? UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredRead(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWrite(ref Credential credential, int flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDelete(string target, int type, int flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);
}
