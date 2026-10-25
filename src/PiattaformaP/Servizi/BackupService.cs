using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PiattaformaP.Dati;

namespace PiattaformaP.Servizi;

/// <param name="Nome">Nome del file nella cartella dei backup.</param>
/// <param name="Data">Quando è stato fatto.</param>
/// <param name="Dimensione">Dimensione in byte.</param>
/// <param name="Automatico">Fatto all'avvio (e quindi soggetto a pulizia).</param>
public record InfoBackup(string Nome, DateTime Data, long Dimensione, bool Automatico);

/// <param name="Nome">Come mostrarla, es. "E:\ (CHIAVETTA)".</param>
/// <param name="Radice">Percorso della radice dell'unità.</param>
/// <param name="SpazioLibero">Byte liberi.</param>
public record Unita(string Nome, string Radice, long SpazioLibero);

/// <summary>
/// Backup del database: automatico all'avvio, a mano da Impostazioni,
/// e copia completa (database e allegati) su chiavetta.
/// </summary>
/// <remarks>
/// Le copie usano la backup API di SQLite, che funziona anche mentre l'app è aperta.
/// Le connessioni dei backup non usano il pool, così su Windows i file non restano bloccati.
/// </remarks>
public class BackupService(
    CartelleDati cartelle,
    IDbContextFactory<AppDbContext> dbFactory,
    ImpostazioniService impostazioni,
    TimeProvider timeProvider,
    ILogger<BackupService> logger)
{
    /// <summary>
    /// Backup automatici da tenere; i più vecchi vengono cancellati.
    /// </summary>
    public const int BackupAutomaticiDaTenere = 30;

    /// <summary>
    /// Copie complete da tenere nella cartella automatica (es. OneDrive).
    /// </summary>
    public const int CopieAutomaticheDaTenere = 15;

    /// <summary>
    /// Dopo quanti giorni senza una copia fuori dal PC la Home lo ricorda.
    /// </summary>
    public const int GiorniPromemoria = 30;

    private const string PrefissoCompleto = "bollette_completo_";

    private const string Prefisso = "bollette_";
    private const string SuffissoAutomatico = "_avvio";
    private const string FormatoData = "yyyy-MM-dd_HHmmss";

    /// <summary>
    /// Backup di inizio giornata: una volta al giorno, prima delle migration,
    /// così un aggiornamento andato male si può sempre annullare.
    /// </summary>
    public void BackupAvvio()
    {
        if (!File.Exists(cartelle.Database))
            return;

        var oggi = timeProvider.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (Elenco().Any(b => b.Automatico && b.Nome.StartsWith(Prefisso + oggi, StringComparison.Ordinal)))
            return;

        Copia(cartelle.Database, NuovoPercorso(SuffissoAutomatico));
        PulisciAutomatici();
    }

    /// <summary>
    /// Backup fatto a mano dalla pagina Impostazioni.
    /// </summary>
    public InfoBackup Esegui(string? motivo = null)
    {
        var percorso = NuovoPercorso(motivo is null ? "" : "_" + motivo);
        Copia(cartelle.Database, percorso);

        return Info(new FileInfo(percorso));
    }

    public List<InfoBackup> Elenco()
    {
        if (!Directory.Exists(cartelle.Backup))
            return [];

        return new DirectoryInfo(cartelle.Backup)
            .GetFiles(Prefisso + "*.db")
            .Select(Info)
            .OrderByDescending(b => b.Data)
            .ToList();
    }

    /// <summary>
    /// Rimette il database com'era nel backup indicato.
    /// Prima salva lo stato attuale, così anche il ripristino si può annullare.
    /// </summary>
    public async Task RipristinaAsync(string nome)
    {
        var percorso = PercorsoBackup(nome);

        Esegui("prima-del-ripristino");

        SqliteConnection.ClearAllPools();
        Copia(percorso, cartelle.Database);
        SqliteConnection.ClearAllPools();

        // Un backup di una versione vecchia dell'app va aggiornato.
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Database.MigrateAsync();

        logger.LogInformation("Database ripristinato dal backup {Backup}", nome);
    }

    public void Elimina(string nome) => File.Delete(PercorsoBackup(nome));

    /// <summary>
    /// Chiavette e dischi esterni collegati.
    /// </summary>
    public static List<Unita> UnitaRimovibili()
    {
        var unita = new List<Unita>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady)
                    continue;

                // Su Linux (sviluppo) DriveType non è affidabile (anche /boot risulta rimovibile):
                // le chiavette si riconoscono dal punto di mount.
                var rimovibile = OperatingSystem.IsWindows()
                    ? drive.DriveType == DriveType.Removable
                    : drive.RootDirectory.FullName.StartsWith("/run/media/", StringComparison.Ordinal)
                      || drive.RootDirectory.FullName.StartsWith("/media/", StringComparison.Ordinal);

                if (!rimovibile)
                    continue;

                var etichetta = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "Chiavetta" : drive.VolumeLabel;
                unita.Add(new Unita($"{drive.Name} ({etichetta})", drive.RootDirectory.FullName, drive.AvailableFreeSpace));
            }
            catch (IOException)
            {
                // Unità sparita mentre la leggevamo (chiavetta staccata): si salta.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return unita;
    }

    /// <summary>
    /// Copia completa su chiavetta: uno zip con il database e tutti gli allegati,
    /// nella cartella "Backup bollette" dell'unità.
    /// </summary>
    /// <returns>Il percorso dello zip creato.</returns>
    public Task<string> CopiaSuUnitaAsync(string radice) =>
        CopiaCompletaAsync(Path.Combine(radice, "Backup bollette"));

    /// <summary>
    /// Copia completa giornaliera nella cartella scelta in Impostazioni (es. OneDrive).
    /// Una al giorno; tiene le ultime <see cref="CopieAutomaticheDaTenere"/>.
    /// </summary>
    /// <returns>Lo zip creato, o <see langword="null"/> se non serviva o non è configurata.</returns>
    public async Task<string?> CopiaAutomaticaAsync()
    {
        var cartella = impostazioni.Leggi().CartellaCopiaAutomatica;

        if (string.IsNullOrWhiteSpace(cartella))
            return null;

        var oggi = timeProvider.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (Directory.Exists(cartella)
            && Directory.EnumerateFiles(cartella, $"{PrefissoCompleto}{oggi}_*.zip").Any())
            return null;

        var zip = await CopiaCompletaAsync(cartella);

        foreach (var vecchio in new DirectoryInfo(cartella).GetFiles(PrefissoCompleto + "*.zip")
                     .OrderByDescending(f => f.Name)
                     .Skip(CopieAutomaticheDaTenere))
        {
            try
            {
                vecchio.Delete();
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Impossibile eliminare la copia {Copia}", vecchio.Name);
            }
        }

        return zip;
    }

    /// <summary>
    /// Giorni dall'ultima copia fuori dal PC; <see langword="null"/> se non ne è mai stata fatta una.
    /// </summary>
    public int? GiorniDallUltimaCopiaEsterna()
    {
        var ultima = impostazioni.Leggi().UltimaCopiaEsterna;

        return ultima is null
            ? null
            : (int)(timeProvider.GetLocalNow().DateTime - ultima.Value).TotalDays;
    }

    /// <summary>
    /// Zip con il database (copiato in modo sicuro anche ad app aperta) e tutti gli allegati.
    /// Basta scompattarlo nella cartella "dati" per riavere tutto.
    /// </summary>
    private async Task<string> CopiaCompletaAsync(string cartella)
    {
        Directory.CreateDirectory(cartella);

        var data = timeProvider.GetLocalNow().ToString(FormatoData, CultureInfo.InvariantCulture);
        var zip = Path.Combine(cartella, $"{PrefissoCompleto}{data}.zip");
        var temporaneo = Path.Combine(Path.GetTempPath(), $"bollette_{Guid.NewGuid():N}.db");

        try
        {
            Copia(cartelle.Database, temporaneo);

            await Task.Run(() =>
            {
                using var archivio = ZipFile.Open(zip, ZipArchiveMode.Create);
                archivio.CreateEntryFromFile(temporaneo, "bollette.db", CompressionLevel.Optimal);

                foreach (var file in Directory.EnumerateFiles(cartelle.Allegati))
                    archivio.CreateEntryFromFile(file, "allegati/" + Path.GetFileName(file), CompressionLevel.Fastest);
            });
        }
        catch
        {
            File.Delete(zip);
            throw;
        }
        finally
        {
            File.Delete(temporaneo);
        }

        impostazioni.Modifica(i => i.UltimaCopiaEsterna = timeProvider.GetLocalNow().DateTime);
        logger.LogInformation("Copia completa salvata in {Zip}", zip);

        return zip;
    }

    private static void Copia(string sorgente, string destinazione)
    {
        using var da = new SqliteConnection($"Data Source={sorgente};Mode=ReadOnly;Pooling=False");
        using var a = new SqliteConnection($"Data Source={destinazione};Pooling=False");
        da.Open();
        a.Open();
        da.BackupDatabase(a);
    }

    private string NuovoPercorso(string suffisso)
    {
        var data = timeProvider.GetLocalNow().ToString(FormatoData, CultureInfo.InvariantCulture);
        return Path.Combine(cartelle.Backup, $"{Prefisso}{data}{suffisso}.db");
    }

    /// <summary>
    /// Percorso di un backup per nome, senza permettere di uscire dalla cartella.
    /// </summary>
    private string PercorsoBackup(string nome)
    {
        var percorso = Path.Combine(cartelle.Backup, Path.GetFileName(nome));

        if (!File.Exists(percorso))
            throw new ErroreValidazione("Il backup non esiste più.");

        return percorso;
    }

    private void PulisciAutomatici()
    {
        foreach (var vecchio in Elenco().Where(b => b.Automatico).Skip(BackupAutomaticiDaTenere))
        {
            try
            {
                File.Delete(Path.Combine(cartelle.Backup, vecchio.Nome));
            }
            catch (IOException ex)
            {
                logger.LogWarning(ex, "Impossibile eliminare il backup {Backup}", vecchio.Nome);
            }
        }
    }

    private static InfoBackup Info(FileInfo file)
    {
        var parteData = file.Name[Prefisso.Length..].Split('_', 3);
        var data = parteData.Length >= 2
                   && DateTime.TryParseExact($"{parteData[0]}_{parteData[1]}", FormatoData,
                       CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d
            : file.LastWriteTime;

        return new InfoBackup(
            file.Name,
            data,
            file.Length,
            file.Name.EndsWith(SuffissoAutomatico + ".db", StringComparison.Ordinal));
    }
}
