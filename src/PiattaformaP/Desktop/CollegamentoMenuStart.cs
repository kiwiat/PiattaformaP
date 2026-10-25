using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using System.Text;

namespace PiattaformaP.Desktop;

/// <summary>
/// Collegamento "Le bollette" nel menu Start, con l'identificativo dell'app (AppUserModelID).
/// </summary>
/// <remarks>
/// Su Windows 10 le notifiche di un programma non installato dallo Store vengono mostrate
/// solo se nel menu Start c'è un collegamento con lo stesso identificativo usato per la notifica:
/// altrimenti Windows le scarta senza dare errori. Comodo anche per papà: l'app si trova cercando "bollette".
/// Il collegamento si scrive con le interfacce COM della shell (IShellLink + IPropertyStore).
/// </remarks>
[SupportedOSPlatform("windows")]
public static class CollegamentoMenuStart
{
    public static string Percorso => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Le bollette.lnk");

    /// <summary>
    /// Crea (o aggiorna, se l'exe è stato spostato) il collegamento.
    /// </summary>
    public static void Crea(string percorsoExe, string idApp)
    {
        var collegamento = (IShellLinkW)new ShellLink();
        collegamento.SetPath(percorsoExe);
        collegamento.SetWorkingDirectory(Path.GetDirectoryName(percorsoExe)!);
        collegamento.SetDescription("Le bollette di casa");
        collegamento.SetIconLocation(percorsoExe, 0);

        var proprieta = (IPropertyStore)collegamento;
        var chiave = ChiaveAppUserModelId;
        var valore = PropVariant.Stringa(idApp);

        try
        {
            proprieta.SetValue(ref chiave, ref valore);
            proprieta.Commit();
        }
        finally
        {
            valore.Libera();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Percorso)!);
        ((IPersistFile)collegamento).Save(Percorso, true);
    }

    /// <summary>
    /// System.AppUserModel.ID
    /// </summary>
    private static PropertyKey ChiaveAppUserModelId =>
        new() { FormatId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), PropertyId = 5 };

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr data, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
        void SetValue(ref PropertyKey key, ref PropVariant value);
        void Commit();
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    /// <summary>
    /// PROPVARIANT ridotto a quello che serve: una stringa (VT_LPWSTR).
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        private const ushort VtLpwstr = 31;

        [FieldOffset(0)] private ushort tipo;
        [FieldOffset(8)] private IntPtr valore;

        public static PropVariant Stringa(string testo) =>
            new() { tipo = VtLpwstr, valore = Marshal.StringToCoTaskMemUni(testo) };

        public void Libera()
        {
            if (valore != IntPtr.Zero)
                Marshal.FreeCoTaskMem(valore);

            valore = IntPtr.Zero;
        }
    }
}
