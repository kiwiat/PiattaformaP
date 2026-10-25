using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security;
using System.Text;
using Microsoft.Win32;
using PiattaformaP.Servizi;

namespace PiattaformaP.Desktop;

/// <summary>
/// Mostra il promemoria come notifica del sistema.
/// </summary>
/// <remarks>
/// Su Windows è una notifica vera (in basso a destra e nel Centro notifiche), con mittente
/// "Le bollette" e la nostra icona; cliccandola si apre l'app. Per non aggiungere librerie
/// la si mostra tramite PowerShell (c'è su ogni Windows 10), che parla con le API di Windows.
/// Su Linux, in sviluppo, si usa notify-send per vedere testo e logica.
/// </remarks>
public static class Notifiche
{
    /// <summary>
    /// Identificativo dell'app per Windows: decide nome e icona del mittente della notifica.
    /// </summary>
    public const string IdApp = "PiattaformaP.Bollette";

    /// <summary>
    /// Indirizzo che riapre l'app quando si clicca la notifica (registrato in HKCU).
    /// </summary>
    public const string Protocollo = "bollette";

    public static void Mostra(Promemoria promemoria, string percorsoExe, string cartellaDati)
    {
        if (OperatingSystem.IsWindows())
        {
            RegistraMittente(percorsoExe, cartellaDati);
            MostraSuWindows(promemoria);
        }
        else if (OperatingSystem.IsLinux())
        {
            Process.Start(new ProcessStartInfo("notify-send")
            {
                ArgumentList = { "--app-name=Le bollette", promemoria.Titolo, string.Join('\n', promemoria.Righe) },
                UseShellExecute = false
            })?.WaitForExit(5000);
        }
    }

    /// <summary>
    /// XML della notifica di Windows (formato "ToastGeneric").
    /// </summary>
    internal static string XmlNotifica(Promemoria promemoria)
    {
        var testo = new StringBuilder();

        foreach (var riga in promemoria.Righe.Take(2))
            testo.Append($"<text>{SecurityElement.Escape(riga)}</text>");

        // Windows mostra al massimo tre righe di testo: le altre bollette vanno in coda alla seconda.
        if (promemoria.Righe.Count > 2)
        {
            var resto = string.Join(" · ", promemoria.Righe.Skip(2));
            testo.Insert(testo.Length - "</text>".Length, SecurityElement.Escape(" · " + resto));
        }

        return $"""
                <toast launch="{Protocollo}:apri" activationType="protocol" scenario="reminder">
                  <visual><binding template="ToastGeneric"><text>{SecurityElement.Escape(promemoria.Titolo)}</text>{testo}</binding></visual>
                  <actions>
                    <action content="Apri le bollette" activationType="protocol" arguments="{Protocollo}:apri" />
                    <action content="Più tardi" activationType="system" arguments="dismiss" />
                  </actions>
                </toast>
                """;
    }

    /// <summary>
    /// Script PowerShell che mostra la notifica con il nostro mittente.
    /// </summary>
    internal static string ScriptPowerShell(Promemoria promemoria) =>
        $"""
         [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null
         [Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] | Out-Null
         $xml = New-Object Windows.Data.Xml.Dom.XmlDocument
         $xml.LoadXml('{XmlNotifica(promemoria).Replace("'", "''")}')
         $notifica = New-Object Windows.UI.Notifications.ToastNotification $xml
         [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('{IdApp}').Show($notifica)
         """;

    [SupportedOSPlatform("windows")]
    private static void MostraSuWindows(Promemoria promemoria)
    {
        // -EncodedCommand (UTF-16 in base64): niente problemi con virgolette, accenti ed emoji.
        var comando = Convert.ToBase64String(Encoding.Unicode.GetBytes(ScriptPowerShell(promemoria)));

        using var processo = Process.Start(new ProcessStartInfo("powershell.exe")
        {
            ArgumentList = { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-EncodedCommand", comando },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        }) ?? throw new InvalidOperationException("PowerShell non parte.");

        // Si leggono gli errori: prima una notifica scartata non lasciava nessuna traccia.
        var errori = processo.StandardError.ReadToEndAsync();
        _ = processo.StandardOutput.ReadToEndAsync();

        if (!processo.WaitForExit(30_000))
        {
            processo.Kill();
            throw new InvalidOperationException("PowerShell non ha risposto entro 30 secondi.");
        }

        var testoErrori = errori.Result.Trim();

        if (processo.ExitCode != 0 || testoErrori.Length > 0)
            throw new InvalidOperationException($"PowerShell (codice {processo.ExitCode}): {testoErrori}");
    }

    /// <summary>
    /// Registra (solo per l'utente, niente amministratore) il mittente "Le bollette":
    /// il collegamento nel menu Start con il suo identificativo (senza, Windows 10 scarta la notifica),
    /// nome e icona, e l'indirizzo bollette: che riapre l'app dal clic sulla notifica.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static void RegistraMittente(string percorsoExe, string cartellaDati)
    {
        CollegamentoMenuStart.Crea(percorsoExe, IdApp);

        var icona = Path.Combine(cartellaDati, "icona.png");

        if (!File.Exists(icona))
        {
            using var risorsa = typeof(Notifiche).Assembly.GetManifestResourceStream("bollette.png");
            using var file = File.Create(icona);
            risorsa?.CopyTo(file);
        }

        using (var mittente = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{IdApp}"))
        {
            mittente.SetValue("DisplayName", "Le bollette");
            mittente.SetValue("IconUri", icona);
            mittente.SetValue("ShowInSettings", 1, RegistryValueKind.DWord);
        }

        using var protocollo = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{Protocollo}");
        protocollo.SetValue("", "URL:Le bollette");
        protocollo.SetValue("URL Protocol", "");

        using var comando = protocollo.CreateSubKey(@"shell\open\command");
        comando.SetValue("", $"\"{percorsoExe}\" \"%1\"");
    }
}
