using Microsoft.AspNetCore.Components.Server.Circuits;
using PiattaformaP.Servizi;

namespace PiattaformaP.Desktop;

/// <summary>
/// Conta le finestre collegate in questo momento (le connessioni di Blazor).
/// </summary>
/// <remarks>
/// Conta le connessioni e non i circuiti: quando la finestra si chiude la connessione
/// cade subito, mentre il circuito Blazor resta vivo qualche minuto in attesa di riconnessione.
/// </remarks>
public class ContatoreFinestre(TimeProvider timeProvider) : CircuitHandler
{
    private int collegate;
    private int maiCollegata = 1;
    private long ultimaChiusura = timeProvider.GetTimestamp();

    public int Collegate => Volatile.Read(ref collegate);

    /// <summary>
    /// <see langword="true"/> finché nessuna finestra si è ancora collegata (app appena avviata).
    /// </summary>
    public bool MaiCollegata => Volatile.Read(ref maiCollegata) == 1;

    /// <summary>
    /// Da quanto tempo non c'è nessuna finestra collegata (o da quanto è partita l'app).
    /// </summary>
    public TimeSpan TempoSenzaFinestre => timeProvider.GetElapsedTime(Interlocked.Read(ref ultimaChiusura));

    /// <summary>
    /// Riparte da zero il conteggio del tempo senza finestre (es. al risveglio dallo standby).
    /// </summary>
    public void Rimanda() => Interlocked.Exchange(ref ultimaChiusura, timeProvider.GetTimestamp());

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref collegate);
        Volatile.Write(ref maiCollegata, 0);
        return Task.CompletedTask;
    }

    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (Interlocked.Decrement(ref collegate) == 0)
            Interlocked.Exchange(ref ultimaChiusura, timeProvider.GetTimestamp());

        return Task.CompletedTask;
    }
}

/// <summary>
/// Spegne l'applicazione pochi secondi dopo la chiusura dell'ultima finestra:
/// sul PC di papà non deve restare niente acceso, e l'exe si deve poter sostituire subito.
/// </summary>
/// <remarks>
/// I secondi di attesa coprono il ricaricamento della pagina (la connessione cade e torna subito).
/// All'avvio l'attesa è più lunga, perché su un PC lento Edge può metterci un po' ad aprirsi.
/// </remarks>
public class ChiusuraAutomatica(
    ContatoreFinestre finestre,
    TimeProvider timeProvider,
    BackupService backup,
    IHostApplicationLifetime lifetime,
    IConfiguration configurazione,
    ILogger<ChiusuraAutomatica> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var dopoChiusura = TimeSpan.FromSeconds(configurazione.GetValue("Avvio:SecondiPrimaDiChiudere", 10));
        var allAvvio = TimeSpan.FromSeconds(configurazione.GetValue("Avvio:SecondiAttesaPrimaFinestra", 120));
        var intervallo = TimeSpan.FromSeconds(2);
        using var timer = new PeriodicTimer(intervallo);
        // Orologio di sistema, non il cronometro: su alcuni sistemi il cronometro si ferma in standby.
        var ultimoGiro = timeProvider.GetUtcNow();

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            // Molto più tempo del previsto dall'ultimo giro: il PC era in standby.
            // La finestra si sta riconnettendo, quindi si aspetta di nuovo da capo.
            if (timeProvider.GetUtcNow() - ultimoGiro > intervallo * 10)
                finestre.Rimanda();

            ultimoGiro = timeProvider.GetUtcNow();

            var attesa = finestre.MaiCollegata ? allAvvio : dopoChiusura;

            if (finestre.Collegate > 0 || finestre.TempoSenzaFinestre < attesa)
                continue;

            logger.LogInformation("Nessuna finestra aperta: chiusura dell'applicazione");
            await CopiaPrimaDiChiudereAsync();
            lifetime.StopApplication();
            return;
        }
    }

    /// <summary>
    /// Ultima copia nel cloud con le modifiche di questa apertura (se ce ne sono):
    /// se il PC si rompe stanotte, quello che papà ha inserito oggi è già salvo.
    /// </summary>
    private async Task CopiaPrimaDiChiudereAsync()
    {
        try
        {
            await backup.CopiaAutomaticaAsync().WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch (Exception ex)
        {
            // Senza rete o con Drive scollegato si chiude lo stesso: ci pensa il prossimo avvio.
            logger.LogWarning(ex, "Copia alla chiusura non riuscita");
        }
    }
}
