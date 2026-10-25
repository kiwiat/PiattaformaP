namespace PiattaformaP.Servizi;

/// <summary>
/// Crea le bollette delle bollette fisse (e svuota il cestino delle bollette più vecchie di 30 giorni)
/// all'avvio e poi ogni ora
/// (se il PC resta acceso oltre la mezzanotte, le nuove compaiono lo stesso).
/// </summary>
public class GeneratoreWorker(
    GeneratoreBollette generatore,
    IServiceScopeFactory scope,
    ILogger<GeneratoreWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));

        do
        {
            try
            {
                var esito = await generatore.GeneraAsync(stoppingToken);

                if (esito.Create > 0 || esito.PagateInAutomatico > 0)
                    logger.LogInformation("Bollette fisse: {Create} create, {Pagate} pagate in automatico",
                        esito.Create, esito.PagateInAutomatico);

                await using var servizi = scope.CreateAsyncScope();
                var cancellate = await servizi.ServiceProvider.GetRequiredService<BolletteService>().SvuotaCestinoVecchioAsync();

                if (cancellate > 0)
                    logger.LogInformation("Cestino: {Cancellate} bollette cancellate dopo 30 giorni", cancellate);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Errore nella generazione delle bollette fisse");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
