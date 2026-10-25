using Microsoft.AspNetCore.Components.Server.Circuits;

namespace PiattaformaP.Desktop;

/// <summary>
/// Conta le finestre aperte (i circuiti di Blazor).
/// </summary>
public class ContatoreFinestre(TimeProvider timeProvider) : CircuitHandler
{
    private int aperte;
    private long ultimaChiusura = timeProvider.GetTimestamp();

    public int Aperte => Volatile.Read(ref aperte);

    /// <summary>
    /// Da quanto tempo non c'è nessuna finestra aperta (o da quanto è partita l'app).
    /// </summary>
    public TimeSpan TempoSenzaFinestre => timeProvider.GetElapsedTime(Interlocked.Read(ref ultimaChiusura));

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref aperte);
        return Task.CompletedTask;
    }

    public override Task OnCircuitClosedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (Interlocked.Decrement(ref aperte) == 0)
            Interlocked.Exchange(ref ultimaChiusura, timeProvider.GetTimestamp());

        return Task.CompletedTask;
    }
}

/// <summary>
/// Spegne l'applicazione quando tutte le finestre sono chiuse da un po':
/// sul PC di papà non deve restare niente acceso in background.
/// </summary>
/// <remarks>
/// Blazor tiene vivo un circuito disconnesso per qualche minuto (per riconnettersi
/// se il PC va in standby), quindi lo spegnimento arriva qualche minuto dopo la chiusura.
/// </remarks>
public class ChiusuraAutomatica(
    ContatoreFinestre finestre,
    IHostApplicationLifetime lifetime,
    IConfiguration configurazione,
    ILogger<ChiusuraAutomatica> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var attesa = TimeSpan.FromMinutes(configurazione.GetValue("Avvio:MinutiPrimaDiChiudere", 2.0));
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (finestre.Aperte > 0 || finestre.TempoSenzaFinestre < attesa)
                continue;

            logger.LogInformation("Nessuna finestra aperta: chiusura dell'applicazione");
            lifetime.StopApplication();
            return;
        }
    }
}
