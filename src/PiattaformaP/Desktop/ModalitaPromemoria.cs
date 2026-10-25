using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using PiattaformaP.Dati;
using PiattaformaP.Servizi;

namespace PiattaformaP.Desktop;

/// <summary>
/// "Bollette.exe --promemoria", lanciato dall'attività pianificata: controlla le scadenze,
/// mostra la notifica se serve e si chiude. Niente server e niente finestra: pochi secondi.
/// </summary>
public static class ModalitaPromemoria
{
    public static async Task EseguiAsync(string[] args)
    {
        var configurazione = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables()
            .AddCommandLine(args.Where(a => a != AttivitaPianificata.ArgomentoPromemoria).ToArray())
            .Build();

        var cartelle = CartelleDati.DaConfigurazione(configurazione, Directory.GetCurrentDirectory());
        using var log = LoggerFactory.Create(l => l.AddProvider(new LogSuFileProvider(Path.Combine(cartelle.Radice, "log.txt"))));
        var logger = log.CreateLogger("Promemoria");

        try
        {
            // App mai aperta su questo PC: niente da ricordare.
            if (!File.Exists(cartelle.Database))
                return;

            var impostazioni = new ImpostazioniService(cartelle, log.CreateLogger<ImpostazioniService>());

            var attuali = impostazioni.Leggi();

            if (!attuali.PromemoriaAttivo)
                return;

            // Con la data del PC sbagliata le scadenze sarebbero tutte sbagliate: meglio tacere.
            if (attuali.UltimaDataVista is { } ultima && ultima - DateTime.Now > TimeSpan.FromDays(1))
            {
                logger.LogWarning("Promemoria saltato: la data del computer sembra sbagliata");
                return;
            }

            var promemoria = new PromemoriaService(Factory(cartelle), impostazioni, TimeProvider.System);

            if (promemoria.GiaAvvisatoOggi())
                return;

            var oggi = await promemoria.CalcolaAsync();

            if (oggi is null)
                return;

            Notifiche.Mostra(oggi, Environment.ProcessPath!, cartelle.Radice);
            promemoria.SegnaAvvisato();
            logger.LogInformation("Promemoria mostrato: {Titolo}", oggi.Titolo);
        }
        catch (Exception ex)
        {
            // Un promemoria mancato non è grave; un errore a schermo alle 7:30 sì.
            logger.LogError(ex, "Promemoria non riuscito");
        }
    }

    private static IDbContextFactory<AppDbContext> Factory(CartelleDati cartelle) =>
        new PooledDbContextFactory<AppDbContext>(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(cartelle.ConnectionString).Options);
}
