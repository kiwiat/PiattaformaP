using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using PiattaformaP.Servizi;

namespace PiattaformaP.Desktop;

/// <summary>
/// Toglie dal PC quello che avevano creato i promemoria con notifica delle versioni 1.2 e 1.3,
/// poi eliminati: l'attività pianificata, il collegamento nel menu Start, le voci di registro.
/// </summary>
/// <remarks>
/// Senza questa pulizia l'attività pianificata continuerebbe a lanciare "Bollette.exe --promemoria"
/// ogni mattina, e la nuova versione aprirebbe l'app. Si fa una volta sola, in background:
/// se qualcosa non riesce si scrive nel log e l'app va avanti.
/// </remarks>
public static class PuliziaNotifiche
{
    /// <summary>
    /// Argomento con cui l'attività pianificata lanciava l'exe: ora l'exe toglie l'attività ed esce.
    /// </summary>
    public const string ArgomentoPromemoria = "--promemoria";

    /// <summary>
    /// Prefisso degli indirizzi "bollette:" con cui il clic su una vecchia notifica apriva l'app.
    /// </summary>
    public const string Protocollo = "bollette:";

    private const string NomeAttivita = "Le bollette - promemoria";
    private const string IdApp = "PiattaformaP.Bollette";

    public static void Esegui(ImpostazioniService impostazioni, ILogger logger)
    {
        if (impostazioni.Leggi().PuliziaNotificheFatta)
            return;

        if (OperatingSystem.IsWindows())
        {
            Prova(TogliAttivita, "attività pianificata", logger);
            Prova(() => File.Delete(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Le bollette.lnk")), "collegamento nel menu Start", logger);
            Prova(TogliRegistro, "voci di registro", logger);
        }

        Prova(() => File.Delete(Path.Combine(impostazioni.CartellaDati, "icona.png")), "icona", logger);

        impostazioni.Modifica(i => i.PuliziaNotificheFatta = true);
        logger.LogInformation("Resti dei promemoria con notifica tolti");
    }

    /// <summary>
    /// Toglie l'attività pianificata (se non c'è, schtasks fallisce e va bene così).
    /// </summary>
    public static void TogliAttivita()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var processo = Process.Start(new ProcessStartInfo("schtasks.exe")
        {
            ArgumentList = { "/Delete", "/TN", NomeAttivita, "/F" },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        });

        processo?.WaitForExit(30_000);
    }

    [SupportedOSPlatform("windows")]
    private static void TogliRegistro()
    {
        Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\AppUserModelId\{IdApp}", throwOnMissingSubKey: false);
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\bollette", throwOnMissingSubKey: false);
    }

    private static void Prova(Action azione, string cosa, ILogger logger)
    {
        try
        {
            azione();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Pulizia dei promemoria: impossibile togliere {Cosa}", cosa);
        }
    }
}
