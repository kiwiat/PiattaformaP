using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dati;

namespace PiattaformaP.Servizi;

/// <summary>
/// Prepara il database all'avvio, prima che l'app lo usi.
/// </summary>
/// <remarks>
/// 1. Controllo di integrità: se il file è rovinato (blackout, disco che cede) viene messo da parte
///    e si torna da soli all'ultimo backup buono; l'avviso resta in Home finché papà non lo chiude.
/// 2. Backup giornaliero.
/// 3. Backup in più se ci sono aggiornamenti del database da applicare (nuova versione dell'app):
///    quello giornaliero può essere di stamattina, e si perderebbe quanto inserito dopo.
/// 4. Aggiornamento del database (migration).
/// </remarks>
public class PreparazioneDatabase(
    CartelleDati cartelle,
    IDbContextFactory<AppDbContext> dbFactory,
    BackupService backup,
    ImpostazioniService impostazioni,
    TimeProvider timeProvider,
    ILogger<PreparazioneDatabase> logger)
{
    public async Task PreparaAsync()
    {
        backup.RegistraDataVista();

        if (File.Exists(cartelle.Database) && !BackupService.DatabaseIntegro(cartelle.Database))
            RipristinaDatabaseRovinato();

        backup.BackupAvvio();

        await using var db = await dbFactory.CreateDbContextAsync();

        if (File.Exists(cartelle.Database) && (await db.Database.GetPendingMigrationsAsync()).Any())
        {
            backup.Esegui("prima-aggiornamento");
            logger.LogInformation("Backup fatto prima di aggiornare il database");
        }

        await db.Database.MigrateAsync();
    }

    /// <summary>
    /// Mette da parte il database rovinato e rimette l'ultimo backup che passa il controllo.
    /// Senza backup buoni si riparte vuoti: la Home propone allora il recupero da Google Drive o chiavetta.
    /// </summary>
    private void RipristinaDatabaseRovinato()
    {
        logger.LogCritical("Il database {Database} è rovinato", cartelle.Database);

        SqliteConnection.ClearAllPools();

        var data = timeProvider.GetLocalNow().ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);
        var messoDaParte = Path.Combine(cartelle.Radice, $"bollette_rovinato_{data}.db");
        File.Move(cartelle.Database, messoDaParte);

        foreach (var file in new[] { "-wal", "-shm" }.Select(s => cartelle.Database + s).Where(File.Exists))
            File.Move(file, messoDaParte + Path.GetFileName(file)[^4..]);

        var buono = backup.Elenco().FirstOrDefault(b => BackupService.DatabaseIntegro(Path.Combine(cartelle.Backup, b.Nome)));

        if (buono is not null)
        {
            BackupService.Copia(Path.Combine(cartelle.Backup, buono.Nome), cartelle.Database);

            impostazioni.Modifica(i => i.AvvisoDatabase =
                $"Il file delle bollette si era rovinato (forse per un blackout). Ho rimesso la copia di " +
                $"{buono.Data.ToString("dddd d MMMM 'alle' HH:mm", CultureInfo.GetCultureInfo("it-IT"))}: " +
                "controlla che ci siano le ultime bollette inserite.");

            logger.LogWarning("Ripristinato il backup {Backup}; il file rovinato è in {File}", buono.Nome, messoDaParte);
        }
        else
        {
            impostazioni.Modifica(i =>
            {
                i.AvvisoDatabase = "Il file delle bollette si era rovinato e sul computer non c'erano copie buone. " +
                                   "Recupera le bollette dalla copia su Google Drive o dalla chiavetta.";
                i.SceltaRecuperoFatta = false;
            });

            logger.LogError("Nessun backup buono: si riparte vuoti, il file rovinato è in {File}", messoDaParte);
        }
    }
}
