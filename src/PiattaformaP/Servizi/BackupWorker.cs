namespace PiattaformaP.Servizi;

/// <summary>
/// Fa la copia completa giornaliera nella cartella automatica (es. OneDrive), se è stata scelta.
/// Parte un minuto dopo l'avvio, per non rallentare l'apertura su un PC lento.
/// </summary>
public class BackupWorker(BackupService backup, ILogger<BackupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));

        do
        {
            try
            {
                backup.RegistraDataVista();
                await backup.CopiaAutomaticaAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Cartella sparita, OneDrive non collegato, disco pieno: si riprova più tardi.
                logger.LogError(ex, "Copia automatica non riuscita");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
