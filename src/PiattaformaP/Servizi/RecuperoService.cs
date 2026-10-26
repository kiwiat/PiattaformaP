using System.IO.Compression;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dati;

namespace PiattaformaP.Servizi;

/// <param name="Percorso">Dove sta lo zip.</param>
/// <param name="Data">Quando è stata fatta la copia.</param>
/// <param name="Bollette">Quante bollette contiene.</param>
/// <param name="Origine">Da dove viene, a parole: "Google Drive", "Chiavetta E:\"…</param>
/// <param name="Cloud">Viene da una cartella sincronizzata (non da una chiavetta).</param>
public record CopiaTrovata(string Percorso, DateTime Data, int Bollette, string Origine, bool Cloud);

/// <param name="Percorso">Cartella in cui cercare gli zip.</param>
/// <param name="Origine">Come chiamarla nelle pagine.</param>
/// <param name="Cloud">È una cartella sincronizzata.</param>
public record CartellaCopie(string Percorso, string Origine, bool Cloud);

/// <summary>
/// Recupero dopo la perdita del PC: cerca le copie complete (Google Drive, OneDrive,
/// cartella automatica, chiavette collegate) e rimette a posto database e allegati.
/// </summary>
/// <remarks>
/// Protocollo per papà: reinstalla Google Drive, reinstalla l'app, premi "Recupera".
/// Il recupero salva prima lo stato attuale, quindi si può sempre annullare.
/// </remarks>
public class RecuperoService(
    CartelleDati cartelle,
    IDbContextFactory<AppDbContext> dbFactory,
    ImpostazioniService impostazioni,
    BackupService backup,
    ILogger<RecuperoService> logger,
    Func<IEnumerable<CartellaCopie>>? cartelleDaControllare = null)
{
    /// <summary>
    /// Quanti zip leggere per ogni cartella (i più recenti): leggerli tutti su un PC lento
    /// e con Google Drive in streaming sarebbe inutilmente lungo.
    /// </summary>
    private const int ZipPerCartella = 3;

    /// <summary>
    /// <see langword="true"/> se non c'è nessuna bolletta né bolletta fissa: PC nuovo o appena reinstallato.
    /// </summary>
    public async Task<bool> DatabaseVuotoAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();

        return !await db.Bollette.IgnoreQueryFilters().AnyAsync() && !await db.BolletteFisse.AnyAsync();
    }

    /// <summary>
    /// La Home deve proporre il recupero: database vuoto e scelta non ancora fatta.
    /// </summary>
    public async Task<bool> DaProporreAsync() =>
        !impostazioni.Leggi().SceltaRecuperoFatta && await DatabaseVuotoAsync();

    /// <summary>
    /// "No, inizio da zero": la Home non propone più il recupero.
    /// </summary>
    public void InizioDaZero() => impostazioni.Modifica(i => i.SceltaRecuperoFatta = true);

    /// <summary>
    /// Copie complete valide trovate, dalla più recente.
    /// </summary>
    public async Task<List<CopiaTrovata>> CercaAsync()
    {
        var cartelleCopie = (cartelleDaControllare ?? CartelleStandard)()
            .DistinctBy(c => Path.GetFullPath(c.Percorso))
            .ToList();

        // Leggere gli zip vuol dire scompattarli: lo si fa fuori dal thread della pagina.
        return await Task.Run(() =>
        {
            var trovate = new List<CopiaTrovata>();

            foreach (var cartella in cartelleCopie)
            {
                try
                {
                    if (!Directory.Exists(cartella.Percorso))
                        continue;

                    var zip = new DirectoryInfo(cartella.Percorso)
                        .GetFiles("bollette_completo_*.zip")
                        .OrderByDescending(f => f.Name)
                        .Take(ZipPerCartella);

                    foreach (var file in zip)
                    {
                        if (BackupService.ContaBolletteNelloZip(file.FullName) is { } bollette)
                            trovate.Add(new CopiaTrovata(file.FullName, BackupService.DataDalNome(file), bollette,
                                cartella.Origine, cartella.Cloud));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(ex, "Impossibile leggere le copie in {Cartella}", cartella.Percorso);
                }
            }

            return trovate.OrderByDescending(c => c.Data).ToList();
        });
    }

    /// <summary>
    /// La copia da proporre: la più recente che contiene almeno una bolletta.
    /// </summary>
    public async Task<CopiaTrovata?> MiglioreAsync() =>
        (await CercaAsync()).FirstOrDefault(c => c.Bollette > 0);

    /// <summary>
    /// Rimette database e allegati com'erano nella copia.
    /// Se la copia viene dal cloud e la copia automatica non è attiva, la riattiva lì.
    /// </summary>
    public async Task RecuperaAsync(CopiaTrovata copia)
    {
        if (BackupService.ContaBolletteNelloZip(copia.Percorso) is null)
            throw new ErroreValidazione("La copia non si legge: prova con un'altra.");

        // Lo stato attuale si salva prima, così anche il recupero si può annullare.
        if (File.Exists(cartelle.Database))
            backup.Esegui("prima-del-recupero");

        var temporaneo = Path.Combine(Path.GetTempPath(), $"bollette_{Guid.NewGuid():N}.db");

        try
        {
            await Task.Run(() =>
            {
                using var archivio = ZipFile.OpenRead(copia.Percorso);
                archivio.GetEntry("bollette.db")!.ExtractToFile(temporaneo);

                foreach (var voce in archivio.Entries.Where(v => v.FullName.StartsWith("allegati/", StringComparison.Ordinal)))
                {
                    // Solo il nome del file: uno zip non deve poter scrivere fuori dalla cartella.
                    var nome = Path.GetFileName(voce.FullName);
                    var destinazione = Path.Combine(cartelle.Allegati, nome);

                    if (nome.Length > 0 && !File.Exists(destinazione))
                        voce.ExtractToFile(destinazione);
                }
            });

            SqliteConnection.ClearAllPools();
            BackupService.Copia(temporaneo, cartelle.Database);
            SqliteConnection.ClearAllPools();
        }
        finally
        {
            File.Delete(temporaneo);
        }

        // Una copia di una versione vecchia dell'app va aggiornata.
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            await db.Database.MigrateAsync();
        }

        impostazioni.Modifica(i =>
        {
            i.SceltaRecuperoFatta = true;

            if (copia.Cloud && string.IsNullOrWhiteSpace(i.CartellaCopiaAutomatica))
            {
                i.CartellaCopiaAutomatica = Path.GetDirectoryName(copia.Percorso);
                i.CopiaAutomaticaSpenta = false;
            }
        });

        logger.LogInformation("Bollette recuperate da {Copia} ({Bollette} bollette)", copia.Percorso, copia.Bollette);

        // Prima copia dal PC nuovo subito: conferma che il cloud funziona e toglie il promemoria.
        try
        {
            await backup.CopiaAutomaticaAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ErroreValidazione or SqliteException)
        {
            // Il recupero è riuscito: una copia nel cloud non andata non deve farlo sembrare fallito.
            logger.LogWarning(ex, "Prima copia automatica dopo il recupero non riuscita");
        }
    }

    /// <summary>
    /// Dove possono essere le copie: la cartella automatica, Google Drive, OneDrive e le chiavette.
    /// </summary>
    private IEnumerable<CartellaCopie> CartelleStandard()
    {
        // Prima Google Drive e OneDrive, così se coincidono con la cartella scelta
        // la copia si presenta con il nome che papà riconosce.
        if (ImpostazioniService.CartellaGoogleDrive() is { } googleDrive)
            yield return new CartellaCopie(googleDrive, "Google Drive", true);

        if (ImpostazioniService.CartellaOneDrive() is { } oneDrive)
            yield return new CartellaCopie(oneDrive, "OneDrive", true);

        var scelta = impostazioni.Leggi().CartellaCopiaAutomatica;

        if (!string.IsNullOrWhiteSpace(scelta))
            yield return new CartellaCopie(scelta, "Copia automatica", true);

        foreach (var unita in BackupService.UnitaRimovibili())
            yield return new CartellaCopie(Path.Combine(unita.Radice, BackupService.CartellaSuUnita), $"Chiavetta {unita.Nome}", false);
    }
}
