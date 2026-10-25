using System.Diagnostics;

namespace PiattaformaP.Desktop;

/// <summary>
/// Apre l'interfaccia in una finestra che sembra un programma:
/// Edge (o Chrome) in modalità app, senza barra degli indirizzi né schede.
/// </summary>
public static class FinestraApp
{
    public static void Apri(string url, ILogger logger)
    {
        try
        {
            var browser = OperatingSystem.IsWindows() ? CercaBrowserWindows() : null;

            if (browser is not null)
            {
                Process.Start(new ProcessStartInfo(browser)
                {
                    ArgumentList = { $"--app={url}", "--window-size=1280,900" },
                    UseShellExecute = false
                });
                return;
            }

            // Nessun Edge/Chrome (o non Windows): il browser predefinito va bene lo stesso.
            if (OperatingSystem.IsLinux())
                Process.Start("xdg-open", url);
            else
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Impossibile aprire la finestra su {Url}", url);
        }
    }

    /// <summary>
    /// Apre una cartella in Esplora file (l'app gira sullo stesso PC di chi la usa).
    /// </summary>
    public static void ApriCartella(string percorso)
    {
        if (OperatingSystem.IsWindows())
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { percorso } });
        else if (OperatingSystem.IsLinux())
            Process.Start("xdg-open", percorso);
        else
            Process.Start("open", percorso);
    }

    private static string? CercaBrowserWindows()
    {
        string[] cartelle =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        ];

        string[] eseguibili =
        [
            Path.Combine("Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine("Google", "Chrome", "Application", "chrome.exe")
        ];

        return eseguibili
            .SelectMany(exe => cartelle.Where(c => !string.IsNullOrEmpty(c)).Select(c => Path.Combine(c, exe)))
            .FirstOrDefault(File.Exists);
    }
}
