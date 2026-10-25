using System.Diagnostics;
using System.Globalization;
using System.Security;
using System.Text;
using PiattaformaP.Servizi;

namespace PiattaformaP.Desktop;

/// <summary>
/// L'attività pianificata di Windows che lancia "Bollette.exe --promemoria"
/// ogni mattina e all'accensione del PC, anche se l'app non è aperta.
/// </summary>
/// <remarks>
/// Si registra per l'utente corrente con schtasks (niente amministratore).
/// A ogni avvio dell'app si controlla che sia allineata a percorso dell'exe e ora scelta:
/// se la cartella dell'app viene spostata, l'attività si aggiorna da sola.
/// </remarks>
public static class AttivitaPianificata
{
    public const string Nome = "Le bollette - promemoria";

    public const string ArgomentoPromemoria = "--promemoria";

    /// <summary>
    /// Allinea l'attività alle impostazioni: la crea, la aggiorna o la toglie.
    /// </summary>
    public static void Sincronizza(ImpostazioniService impostazioni, string percorsoExe, ILogger logger)
    {
        if (!OperatingSystem.IsWindows())
            return;

        // Il mittente si registra a ogni avvio: Windows impiega qualche istante a riconoscere
        // il collegamento nel menu Start, meglio che sia pronto prima della prima notifica.
        try
        {
            Notifiche.RegistraMittente(percorsoExe, impostazioni.CartellaDati);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Impossibile registrare il mittente delle notifiche");
        }

        var attuali = impostazioni.Leggi();
        var desiderata = attuali.PromemoriaAttivo
            ? $"{percorsoExe}|{attuali.OraPromemoria:HH\\:mm}"
            : null;

        if (desiderata == attuali.AttivitaPianificataRegistrata)
            return;

        try
        {
            if (desiderata is null)
                Togli();
            else
                Registra(percorsoExe, attuali.OraPromemoria);

            impostazioni.Modifica(i => i.AttivitaPianificataRegistrata = desiderata);
            logger.LogInformation("Attività pianificata dei promemoria: {Stato}", desiderata ?? "tolta");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Impossibile aggiornare l'attività pianificata dei promemoria");
        }
    }

    /// <summary>
    /// Definizione dell'attività nel formato XML del Task Scheduler.
    /// </summary>
    /// <remarks>
    /// - ogni giorno all'ora scelta, e 2 minuti dopo l'accesso a Windows;
    /// - StartWhenAvailable: se a quell'ora il PC era spento, parte appena possibile;
    /// - anche a batteria, e con un limite di 5 minuti (di solito dura pochi secondi).
    /// </remarks>
    internal static string Xml(string percorsoExe, TimeOnly ora)
    {
        var inizio = new DateTime(2026, 1, 1, ora.Hour, ora.Minute, 0).ToString("s", CultureInfo.InvariantCulture);

        return $"""
                <?xml version="1.0" encoding="UTF-16"?>
                <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
                  <RegistrationInfo>
                    <Description>Ricorda le bollette che scadono domani o oggi.</Description>
                  </RegistrationInfo>
                  <Triggers>
                    <CalendarTrigger>
                      <StartBoundary>{inizio}</StartBoundary>
                      <Enabled>true</Enabled>
                      <ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>
                    </CalendarTrigger>
                    <LogonTrigger>
                      <Enabled>true</Enabled>
                      <Delay>PT2M</Delay>
                    </LogonTrigger>
                  </Triggers>
                  <Principals>
                    <Principal id="Author">
                      <LogonType>InteractiveToken</LogonType>
                      <RunLevel>LeastPrivilege</RunLevel>
                    </Principal>
                  </Principals>
                  <Settings>
                    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                    <StartWhenAvailable>true</StartWhenAvailable>
                    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                    <ExecutionTimeLimit>PT5M</ExecutionTimeLimit>
                    <Enabled>true</Enabled>
                  </Settings>
                  <Actions Context="Author">
                    <Exec>
                      <Command>{SecurityElement.Escape(percorsoExe)}</Command>
                      <Arguments>{ArgomentoPromemoria}</Arguments>
                    </Exec>
                  </Actions>
                </Task>
                """;
    }

    private static void Registra(string percorsoExe, TimeOnly ora)
    {
        var file = Path.Combine(Path.GetTempPath(), $"bollette-attivita-{Guid.NewGuid():N}.xml");

        try
        {
            // schtasks vuole l'XML in UTF-16.
            File.WriteAllText(file, Xml(percorsoExe, ora), Encoding.Unicode);
            Esegui("/Create", "/TN", Nome, "/XML", file, "/F");
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static void Togli()
    {
        try
        {
            Esegui("/Delete", "/TN", Nome, "/F");
        }
        catch (InvalidOperationException)
        {
            // Non c'era: va bene così.
        }
    }

    private static void Esegui(params string[] argomenti)
    {
        var info = new ProcessStartInfo("schtasks.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };

        foreach (var a in argomenti)
            info.ArgumentList.Add(a);

        using var processo = Process.Start(info) ?? throw new InvalidOperationException("schtasks non parte");
        var errore = processo.StandardError.ReadToEnd();
        processo.WaitForExit(30_000);

        if (processo.ExitCode != 0)
            throw new InvalidOperationException($"schtasks {argomenti[0]}: {errore.Trim()}");
    }
}
